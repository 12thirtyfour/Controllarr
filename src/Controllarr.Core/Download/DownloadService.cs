using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Extensions;
using Controllarr.Common.Http;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Common.TPL;
using Controllarr.Core.Download.Clients;
using Controllarr.Core.Download.Pending;
using Controllarr.Core.Exceptions;
using Controllarr.Core.Indexers;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.Download
{
    public interface IDownloadService
    {
        Task DownloadReport(RemoteGame remoteGame, int? downloadClientId);
    }

    public class DownloadService : IDownloadService
    {
        private readonly IProvideDownloadClient _downloadClientProvider;
        private readonly IDownloadClientStatusService _downloadClientStatusService;
        private readonly IIndexerFactory _indexerFactory;
        private readonly IIndexerStatusService _indexerStatusService;
        private readonly IRateLimitService _rateLimitService;
        private readonly IEventAggregator _eventAggregator;
        private readonly ISeedConfigProvider _seedConfigProvider;
        private readonly Logger _logger;

        public DownloadService(IProvideDownloadClient downloadClientProvider,
                               IDownloadClientStatusService downloadClientStatusService,
                               IIndexerFactory indexerFactory,
                               IIndexerStatusService indexerStatusService,
                               IRateLimitService rateLimitService,
                               IEventAggregator eventAggregator,
                               ISeedConfigProvider seedConfigProvider,
                               Logger logger)
        {
            _downloadClientProvider = downloadClientProvider;
            _downloadClientStatusService = downloadClientStatusService;
            _indexerFactory = indexerFactory;
            _indexerStatusService = indexerStatusService;
            _rateLimitService = rateLimitService;
            _eventAggregator = eventAggregator;
            _seedConfigProvider = seedConfigProvider;
            _logger = logger;
        }

        public async Task DownloadReport(RemoteGame remoteGame, int? downloadClientId)
        {
            var filterBlockedClients = remoteGame.Release.PendingReleaseReason == PendingReleaseReason.DownloadClientUnavailable;

            var tags = remoteGame.Series?.Tags;

            if (downloadClientId.HasValue)
            {
                var specificClient = _downloadClientProvider.Get(downloadClientId.Value);
                await DownloadReport(remoteGame, specificClient);

                return;
            }

            var availableClients = _downloadClientProvider.GetDownloadClients(
                remoteGame.Release.DownloadProtocol,
                remoteGame.Release.IndexerId,
                filterBlockedClients,
                tags).ToList();

            if (!availableClients.Any())
            {
                throw new DownloadClientUnavailableException($"No {remoteGame.Release.DownloadProtocol} download client available");
            }

            var triedClients = new HashSet<int>();

            foreach (var downloadClient in availableClients)
            {
                if (triedClients.Contains(downloadClient.Definition.Id))
                {
                    continue;
                }

                try
                {
                    _logger.Debug("Attempting download with client: {0}", downloadClient.Definition.Name);
                    await DownloadReport(remoteGame, downloadClient);

                    _downloadClientProvider.ReportSuccessfulDownloadClient(
                        remoteGame.Release.DownloadProtocol,
                        downloadClient.Definition.Id);

                    return;
                }
                catch (DownloadClientException ex)
                {
                    _logger.Trace(ex, "Unable to add report to download client: {0}", downloadClient.Definition.Name);
                    triedClients.Add(downloadClient.Definition.Id);
                }
                catch (Exception ex)
                {
                    // Rethrow specific exceptions that should not trigger a fallback
                    if (ex is ReleaseDownloadException)
                    {
                        throw;
                    }

                    _logger.Trace(ex, "Unable to add report to download client: {0}", downloadClient.Definition.Name);
                    triedClients.Add(downloadClient.Definition.Id);
                }
            }

            throw new DownloadClientUnavailableException("All '{0}' download clients failed", remoteGame.Release.DownloadProtocol);
        }

        private async Task DownloadReport(RemoteGame remoteGame, IDownloadClient downloadClient)
        {
            Ensure.That(remoteGame.Series, () => remoteGame.Series).IsNotNull();
            Ensure.That(remoteGame.Episodes, () => remoteGame.Episodes).HasItems();

            var downloadTitle = remoteGame.Release.Title;

            if (downloadClient == null)
            {
                throw new DownloadClientUnavailableException($"{remoteGame.Release.DownloadProtocol} Download client isn't configured yet");
            }

            // Get the seed configuration for this release.
            remoteGame.SeedConfiguration = _seedConfigProvider.GetSeedConfiguration(remoteGame);

            // Limit grabs to 2 per second.
            if (remoteGame.Release.DownloadUrl.IsNotNullOrWhiteSpace() && !remoteGame.Release.DownloadUrl.StartsWith("magnet:"))
            {
                try
                {
                    if (Uri.TryCreate(remoteGame.Release.DownloadUrl, UriKind.Absolute, out var parsedUri) &&
                        parsedUri.Host.IsNotNullOrWhiteSpace())
                    {
                        await _rateLimitService.WaitAndPulseAsync(parsedUri.Host, TimeSpan.FromSeconds(2));
                    }
                    else
                    {
                        var url = new HttpUri(remoteGame.Release.DownloadUrl);
                        if (url.Host.IsNotNullOrWhiteSpace())
                        {
                            await _rateLimitService.WaitAndPulseAsync(url.Host, TimeSpan.FromSeconds(2));
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Trace(ex, "Could not determine host for rate limiting: {0}", remoteGame.Release.DownloadUrl);
                }
            }

            IIndexer indexer = null;

            if (remoteGame.Release.IndexerId > 0)
            {
                indexer = _indexerFactory.GetInstance(_indexerFactory.Get(remoteGame.Release.IndexerId));
            }

            string downloadClientId;
            try
            {
                downloadClientId = await downloadClient.Download(remoteGame, indexer);
                _downloadClientStatusService.RecordSuccess(downloadClient.Definition.Id);
                _indexerStatusService.RecordSuccess(remoteGame.Release.IndexerId);
            }
            catch (ReleaseUnavailableException)
            {
                _logger.Trace("Release {0} no longer available on indexer.", remoteGame);
                throw;
            }
            catch (ReleaseBlockedException)
            {
                _logger.Trace("Release {0} previously added to blocklist, not sending to download client again.", remoteGame);
                throw;
            }
            catch (DownloadClientRejectedReleaseException)
            {
                _logger.Trace("Release {0} rejected by download client, possible duplicate.", remoteGame);
                throw;
            }
            catch (ReleaseDownloadException ex)
            {
                if (ex.InnerException is TooManyRequestsException http429)
                {
                    _indexerStatusService.RecordFailure(remoteGame.Release.IndexerId, http429.RetryAfter);
                }
                else
                {
                    _indexerStatusService.RecordFailure(remoteGame.Release.IndexerId);
                }

                throw;
            }

            var episodeGrabbedEvent = new GameGrabbedEvent(remoteGame);
            episodeGrabbedEvent.DownloadClient = downloadClient.Name;
            episodeGrabbedEvent.DownloadClientId = downloadClient.Definition.Id;
            episodeGrabbedEvent.DownloadClientName = downloadClient.Definition.Name;

            if (downloadClientId.IsNotNullOrWhiteSpace())
            {
                episodeGrabbedEvent.DownloadId = downloadClientId;
            }

            _logger.ProgressInfo("Report sent to {0}. Indexer {1}. {2}", downloadClient.Definition.Name, remoteGame.Release.Indexer, downloadTitle);
            _eventAggregator.PublishEvent(episodeGrabbedEvent);
        }
    }
}
