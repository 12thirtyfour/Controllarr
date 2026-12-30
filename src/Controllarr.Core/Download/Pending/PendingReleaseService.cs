using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Crypto;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Configuration.Events;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Download.Aggregation;
using Controllarr.Core.Indexers;
using Controllarr.Core.Jobs;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Queue;
using NLog;

namespace Controllarr.Core.Download.Pending
{
    public interface IPendingReleaseService
    {
        void Add(DownloadDecision decision, PendingReleaseReason reason);
        void AddMany(List<Tuple<DownloadDecision, PendingReleaseReason>> decisions);
        List<ReleaseInfo> GetPending();
        List<RemoteGame> GetPendingRemoteEpisodes(int seriesId);
        List<Queue.Queue> GetPendingQueue();
        Queue.Queue FindPendingQueueItem(int queueId);
        void RemovePendingQueueItems(int queueId);
        RemoteGame OldestPendingRelease(int seriesId, int[] episodeIds);
        List<Queue.Queue> GetPendingQueueObsolete();
        Queue.Queue FindPendingQueueItemObsolete(int queueId);
        void RemovePendingQueueItemsObsolete(int queueId);
    }

    public class PendingReleaseService : IPendingReleaseService,
                                         IHandle<PlatformEditedEvent>,
                                         IHandle<PlatformUpdatedEvent>,
                                         IHandle<PlatformDeletedEvent>,
                                         IHandle<GameGrabbedEvent>,
                                         IHandle<RssSyncCompleteEvent>,
                                         IHandle<QualityProfileUpdatedEvent>,
                                         IHandle<ConfigSavedEvent>,
                                         IHandle<ApplicationStartedEvent>
    {
        private readonly IIndexerStatusService _indexerStatusService;
        private readonly IPendingReleaseRepository _repository;
        private readonly IPlatformService _seriesService;
        private readonly IParsingService _parsingService;
        private readonly ITaskManager _taskManager;
        private readonly IConfigService _configService;
        private readonly IRemoteGameAggregationService _aggregationService;
        private readonly IDownloadClientFactory _downloadClientFactory;
        private readonly IIndexerFactory _indexerFactory;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        private static List<PendingRelease> _pendingReleases = new();

        public PendingReleaseService(IIndexerStatusService indexerStatusService,
                                    IPendingReleaseRepository repository,
                                    IPlatformService seriesService,
                                    IParsingService parsingService,
                                    ITaskManager taskManager,
                                    IConfigService configService,
                                    IRemoteGameAggregationService aggregationService,
                                    IDownloadClientFactory downloadClientFactory,
                                    IIndexerFactory indexerFactory,
                                    IEventAggregator eventAggregator,
                                    Logger logger)
        {
            _indexerStatusService = indexerStatusService;
            _repository = repository;
            _seriesService = seriesService;
            _parsingService = parsingService;
            _taskManager = taskManager;
            _configService = configService;
            _aggregationService = aggregationService;
            _downloadClientFactory = downloadClientFactory;
            _indexerFactory = indexerFactory;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public void Add(DownloadDecision decision, PendingReleaseReason reason)
        {
            AddMany(new List<Tuple<DownloadDecision, PendingReleaseReason>> { Tuple.Create(decision, reason) });
        }

        public void AddMany(List<Tuple<DownloadDecision, PendingReleaseReason>> decisions)
        {
            foreach (var seriesDecisions in decisions.GroupBy(v => v.Item1.RemoteGame.Series.Id))
            {
                var series = seriesDecisions.First().Item1.RemoteGame.Series;
                var alreadyPending = _pendingReleases.Where(p => p.PlatformId == series.Id).SelectList(s => s.Clone());

                // TODO: Do we need IncludeRemoteEpisodes?
                alreadyPending = IncludeRemoteEpisodes(alreadyPending, seriesDecisions.ToDictionaryIgnoreDuplicates(v => v.Item1.RemoteGame.Release.Title, v => v.Item1.RemoteGame));
                var alreadyPendingByEpisode = CreateEpisodeLookup(alreadyPending);

                foreach (var pair in seriesDecisions)
                {
                    var decision = pair.Item1;
                    var reason = pair.Item2;

                    var episodeIds = decision.RemoteGame.Episodes.Select(e => e.Id);

                    var existingReports = episodeIds.SelectMany(v => alreadyPendingByEpisode[v])
                                                    .Distinct().ToList();

                    var matchingReports = existingReports.Where(MatchingReleasePredicate(decision.RemoteGame.Release)).ToList();

                    if (matchingReports.Any())
                    {
                        var matchingReport = matchingReports.First();

                        if (matchingReport.Reason != reason)
                        {
                            if (matchingReport.Reason == PendingReleaseReason.DownloadClientUnavailable)
                            {
                                _logger.Debug("The release {0} is already pending with reason {1}, not changing reason", decision.RemoteGame, matchingReport.Reason);
                            }
                            else
                            {
                                _logger.Debug("The release {0} is already pending with reason {1}, changing to {2}", decision.RemoteGame, matchingReport.Reason, reason);
                                matchingReport.Reason = reason;
                                _repository.Update(matchingReport);
                            }
                        }
                        else
                        {
                            _logger.Debug("The release {0} is already pending with reason {1}, not adding again", decision.RemoteGame, reason);
                        }

                        if (matchingReports.Count > 1)
                        {
                            _logger.Debug("The release {0} had {1} duplicate pending, removing duplicates.", decision.RemoteGame, matchingReports.Count - 1);

                            foreach (var duplicate in matchingReports.Skip(1))
                            {
                                _repository.Delete(duplicate.Id);
                                alreadyPending.Remove(duplicate);
                                alreadyPendingByEpisode = CreateEpisodeLookup(alreadyPending);
                            }
                        }

                        continue;
                    }

                    _logger.Debug("Adding release {0} to pending releases with reason {1}", decision.RemoteGame, reason);
                    Insert(decision, reason);
                }
            }

            UpdatePendingReleases();
        }

        public List<ReleaseInfo> GetPending()
        {
            var releases = _repository.All().Select(p =>
            {
                var release = p.Release;

                release.PendingReleaseReason = p.Reason;

                return release;
            }).ToList();

            if (releases.Any())
            {
                releases = FilterBlockedIndexers(releases);
            }

            return releases;
        }

        public List<RemoteGame> GetPendingRemoteEpisodes(int seriesId)
        {
            return _pendingReleases.Where(p => p.PlatformId == seriesId).Select(p => p.RemoteGame).ToList();
        }

        public List<Queue.Queue> GetPendingQueue()
        {
            var queued = new List<Queue.Queue>();
            var nextRssSync = new Lazy<DateTime>(() => _taskManager.GetNextExecution(typeof(RssSyncCommand)));
            var pendingReleases = _pendingReleases.Where(p => p.Reason != PendingReleaseReason.Fallback).ToList();

            foreach (var pendingRelease in pendingReleases)
            {
                if (pendingRelease.RemoteGame.Episodes.Empty())
                {
                    var noEpisodeItem = GetQueueItem(pendingRelease, nextRssSync, []);

                    noEpisodeItem.ErrorMessage = "Unable to find matching episode(s)";

                    queued.Add(noEpisodeItem);

                    continue;
                }

                queued.Add(GetQueueItem(pendingRelease, nextRssSync, pendingRelease.RemoteGame.Episodes));
            }

            // Return best quality release for each episode group, this may result in multiple for the same episode if the episodes in each release differ
            var deduped = queued.Where(q => q.Episodes.Any())
                                .GroupBy(q => string.Join(",", q.Episodes.Select(e => e.Id).OrderBy(id => id)))
                                .Select(g =>
                                {
                                    var series = g.First().Series;
                                    var profile = series?.QualityProfile?.Value;
                                    var comparer = profile != null && profile.Items.Any()
                                        ? new QualityModelComparer(profile)
                                        : QualityModelComparer.Default;

                                    return g.OrderByDescending(e => e.Quality, comparer)
                                            .ThenBy(q => PrioritizeDownloadProtocol(q.Series, q.Protocol))
                                            .First();
                                });

            return deduped.Concat(queued.Where(q => q.Episodes.Empty())).ToList();
        }

        public List<Queue.Queue> GetPendingQueueObsolete()
        {
            var queued = new List<Queue.Queue>();
            var nextRssSync = new Lazy<DateTime>(() => _taskManager.GetNextExecution(typeof(RssSyncCommand)));
            var pendingReleases = _pendingReleases.Where(p => p.Reason != PendingReleaseReason.Fallback).ToList();

            foreach (var pendingRelease in pendingReleases)
            {
                if (pendingRelease.RemoteGame.Episodes.Empty())
                {
                    var noEpisodeItem = GetQueueItem(pendingRelease, nextRssSync, (Game)null);

                    noEpisodeItem.ErrorMessage = "Unable to find matching episode(s)";

                    queued.Add(noEpisodeItem);

                    continue;
                }

                foreach (var episode in pendingRelease.RemoteGame.Episodes)
                {
                    queued.Add(GetQueueItem(pendingRelease, nextRssSync, episode));
                }
            }

#pragma warning disable CS0612

            // Return best quality release for each episode
            var deduped = queued.Where(q => q.Episode != null).GroupBy(q => q.Episode.Id).Select(g =>
            {
                var series = g.First().Series;
                var profile = series?.QualityProfile?.Value;
                var comparer = profile != null && profile.Items.Any()
                    ? new QualityModelComparer(profile)
                    : QualityModelComparer.Default;

                return g.OrderByDescending(e => e.Quality, comparer)
                    .ThenBy(q => PrioritizeDownloadProtocol(q.Series, q.Protocol))
                    .First();
            });
#pragma warning restore CS0612

            return deduped.ToList();
        }

        public Queue.Queue FindPendingQueueItem(int queueId)
        {
            return GetPendingQueue().SingleOrDefault(p => p.Id == queueId);
        }

        public Queue.Queue FindPendingQueueItemObsolete(int queueId)
        {
            return GetPendingQueue().SingleOrDefault(p => p.Id == queueId);
        }

        public void RemovePendingQueueItems(int queueId)
        {
            var targetItem = FindPendingRelease(queueId);
            if (targetItem == null)
            {
                return;
            }

            var seriesReleases = _repository.AllBySeriesId(targetItem.PlatformId);

            var releasesToRemove = seriesReleases.Where(
                c => c.ParsedGameInfo.SeasonNumbers.SequenceEqual(targetItem.ParsedGameInfo.SeasonNumbers) &&
                     c.ParsedGameInfo.EpisodeNumbers.SequenceEqual(targetItem.ParsedGameInfo.EpisodeNumbers)).ToList();

            if (releasesToRemove.Any())
            {
                _repository.DeleteMany(releasesToRemove.Select(c => c.Id));
                UpdatePendingReleases();
                _eventAggregator.PublishEvent(new PendingReleasesUpdatedEvent());
            }
        }

        public void RemovePendingQueueItemsObsolete(int queueId)
        {
            var targetItem = FindPendingReleaseObsolete(queueId);
            if (targetItem == null)
            {
                return;
            }

            var seriesReleases = _repository.AllBySeriesId(targetItem.PlatformId);

            var releasesToRemove = seriesReleases.Where(
                c => c.ParsedGameInfo.SeasonNumbers.SequenceEqual(targetItem.ParsedGameInfo.SeasonNumbers) &&
                     c.ParsedGameInfo.EpisodeNumbers.SequenceEqual(targetItem.ParsedGameInfo.EpisodeNumbers)).ToList();

            if (releasesToRemove.Any())
            {
                _repository.DeleteMany(releasesToRemove.Select(c => c.Id));
                UpdatePendingReleases();
                _eventAggregator.PublishEvent(new PendingReleasesUpdatedEvent());
            }
        }

        public RemoteGame OldestPendingRelease(int seriesId, int[] episodeIds)
        {
            var seriesReleases = GetPendingReleases(seriesId);

            return seriesReleases.Select(r => r.RemoteGame)
                                 .Where(r => r.Episodes.Select(e => e.Id).Intersect(episodeIds).Any())
                                 .MaxBy(p => p.Release.AgeHours);
        }

        private ILookup<int, PendingRelease> CreateEpisodeLookup(IEnumerable<PendingRelease> alreadyPending)
        {
            return alreadyPending.SelectMany(v => v.RemoteGame.Episodes
                                                   .Select(d => new { Episode = d, PendingRelease = v }))
                                 .ToLookup(v => v.Episode.Id, v => v.PendingRelease);
        }

        private List<ReleaseInfo> FilterBlockedIndexers(List<ReleaseInfo> releases)
        {
            var blockedIndexers = new HashSet<int>(_indexerStatusService.GetBlockedProviders().Select(v => v.ProviderId));

            return releases.Where(release => !blockedIndexers.Contains(release.IndexerId)).ToList();
        }

        private List<PendingRelease> GetPendingReleases()
        {
            return _pendingReleases;
        }

        private List<PendingRelease> GetPendingReleases(int seriesId)
        {
            return _pendingReleases.Where(p => p.PlatformId == seriesId).ToList();
        }

        private List<PendingRelease> IncludeRemoteEpisodes(List<PendingRelease> releases, Dictionary<string, RemoteGame> knownRemoteEpisodes = null)
        {
            var result = new List<PendingRelease>();

            var seriesMap = new Dictionary<int, Platform>();

            if (knownRemoteEpisodes != null)
            {
                foreach (var series in knownRemoteEpisodes.Values.Select(v => v.Series))
                {
                    seriesMap.TryAdd(series.Id, series);
                }
            }

            foreach (var series in _seriesService.GetSeries(releases.Select(v => v.PlatformId).Distinct().Where(v => !seriesMap.ContainsKey(v))))
            {
                seriesMap[series.Id] = series;
            }

            foreach (var release in releases)
            {
                var series = seriesMap.GetValueOrDefault(release.PlatformId);

                // Just in case the series was removed, but wasn't cleaned up yet (housekeeper will clean it up)
                if (series == null)
                {
                    continue;
                }

                // Languages will be empty if added before upgrading to v4, reparsing the languages if they're empty will set it to Unknown or better.
                if (release.ParsedGameInfo.Languages.Empty())
                {
                    release.ParsedGameInfo.Languages = LanguageParser.ParseLanguages(release.Title);
                }

                release.RemoteGame = new RemoteGame
                {
                    Series = series,
                    PlatformMatchType = release.AdditionalInfo?.PlatformMatchType ?? PlatformMatchType.Unknown,
                    ReleaseSource = release.AdditionalInfo?.ReleaseSource ?? ReleaseSourceType.Unknown,
                    ParsedGameInfo = release.ParsedGameInfo,
                    Release = release.Release
                };

                if (knownRemoteEpisodes != null && knownRemoteEpisodes.TryGetValue(release.Release.Title, out var knownRemoteEpisode))
                {
                    release.RemoteGame.MappedSeasonNumber = knownRemoteEpisode.MappedSeasonNumber;
                    release.RemoteGame.Episodes = knownRemoteEpisode.Episodes;
                }
                else if (ValidateParsedGameInfo.ValidateForPlatformType(release.ParsedGameInfo, series))
                {
                    try
                    {
                        var remoteGame = _parsingService.Map(release.ParsedGameInfo, series);

                        release.RemoteGame.MappedSeasonNumber = remoteGame.MappedSeasonNumber;
                        release.RemoteGame.Episodes = remoteGame.Episodes;
                    }
                    catch (InvalidOperationException ex)
                    {
                        _logger.Debug(ex, ex.Message);

                        release.RemoteGame.MappedSeasonNumber = release.ParsedGameInfo.SeasonNumber;
                        release.RemoteGame.Episodes = new List<Game>();
                    }
                }
                else
                {
                    release.RemoteGame.MappedSeasonNumber = release.ParsedGameInfo.SeasonNumber;
                    release.RemoteGame.Episodes = new List<Game>();
                }

                _aggregationService.Augment(release.RemoteGame);

                result.Add(release);
            }

            return result;
        }

        private Queue.Queue GetQueueItem(PendingRelease pendingRelease, Lazy<DateTime> nextRssSync, List<Game> episodes)
        {
            var ect = pendingRelease.Release.PublishDate.AddMinutes(GetDelay(pendingRelease.RemoteGame));

            if (ect < nextRssSync.Value)
            {
                ect = nextRssSync.Value;
            }
            else
            {
                ect = ect.AddMinutes(_configService.RssSyncInterval);
            }

            var timeLeft = ect.Subtract(DateTime.UtcNow);

            if (timeLeft.TotalSeconds < 0)
            {
                timeLeft = TimeSpan.Zero;
            }

            string downloadClientName = null;
            var indexer = _indexerFactory.Find(pendingRelease.Release.IndexerId);

            if (indexer is { DownloadClientId: > 0 })
            {
                var downloadClient = _downloadClientFactory.Find(indexer.DownloadClientId);

                downloadClientName = downloadClient?.Name;
            }

            if (downloadClientName.IsNullOrWhiteSpace())
            {
                var downloadClients = _downloadClientFactory.GetAvailableProviders();
                var client = downloadClients.FirstOrDefault(c => c.Protocol == pendingRelease.Release.DownloadProtocol);
                downloadClientName = client?.Definition?.Name;
            }

            var queue = new Queue.Queue
            {
                Id = GetQueueId(pendingRelease),
                Series = pendingRelease.RemoteGame.Series,
                Episodes = episodes,
                Languages = pendingRelease.RemoteGame.Languages,
                Quality = pendingRelease.RemoteGame.ParsedGameInfo.Quality,
                Title = pendingRelease.Title,
                Size = pendingRelease.RemoteGame.Release.Size,
                SizeLeft = pendingRelease.RemoteGame.Release.Size,
                RemoteGame = pendingRelease.RemoteGame,
                TimeLeft = timeLeft,
                EstimatedCompletionTime = ect,
                Added = pendingRelease.Added,
                Status = Enum.TryParse(pendingRelease.Reason.ToString(), out QueueStatus outValue) ? outValue : QueueStatus.Unknown,
                Protocol = pendingRelease.RemoteGame.Release.DownloadProtocol,
                Indexer = pendingRelease.RemoteGame.Release.Indexer,
                DownloadClient = downloadClientName
            };

            return queue;
        }

        private Queue.Queue GetQueueItem(PendingRelease pendingRelease, Lazy<DateTime> nextRssSync, Game episode)
        {
            var ect = pendingRelease.Release.PublishDate.AddMinutes(GetDelay(pendingRelease.RemoteGame));

            if (ect < nextRssSync.Value)
            {
                ect = nextRssSync.Value;
            }
            else
            {
                ect = ect.AddMinutes(_configService.RssSyncInterval);
            }

            var timeLeft = ect.Subtract(DateTime.UtcNow);

            if (timeLeft.TotalSeconds < 0)
            {
                timeLeft = TimeSpan.Zero;
            }

            string downloadClientName = null;
            var indexer = _indexerFactory.Find(pendingRelease.Release.IndexerId);

            if (indexer is { DownloadClientId: > 0 })
            {
                var downloadClient = _downloadClientFactory.Find(indexer.DownloadClientId);

                downloadClientName = downloadClient?.Name;
            }

            if (downloadClientName.IsNullOrWhiteSpace())
            {
                var downloadClients = _downloadClientFactory.GetAvailableProviders();
                var client = downloadClients.FirstOrDefault(c => c.Protocol == pendingRelease.Release.DownloadProtocol);
                downloadClientName = client?.Definition?.Name;
            }

            var queue = new Queue.Queue
            {
                Id = GetQueueId(pendingRelease, episode),
                Series = pendingRelease.RemoteGame.Series,

#pragma warning disable CS0612
                Episode = episode,
#pragma warning restore CS0612

                Languages = pendingRelease.RemoteGame.Languages,
                Quality = pendingRelease.RemoteGame.ParsedGameInfo.Quality,
                Title = pendingRelease.Title,
                Size = pendingRelease.RemoteGame.Release.Size,
                SizeLeft = pendingRelease.RemoteGame.Release.Size,
                RemoteGame = pendingRelease.RemoteGame,
                TimeLeft = timeLeft,
                EstimatedCompletionTime = ect,
                Added = pendingRelease.Added,
                Status = Enum.TryParse(pendingRelease.Reason.ToString(), out QueueStatus outValue) ? outValue : QueueStatus.Unknown,
                Protocol = pendingRelease.RemoteGame.Release.DownloadProtocol,
                Indexer = pendingRelease.RemoteGame.Release.Indexer,
                DownloadClient = downloadClientName
            };

            return queue;
        }

        private void Insert(DownloadDecision decision, PendingReleaseReason reason)
        {
            _repository.Insert(new PendingRelease
            {
                PlatformId = decision.RemoteGame.Series.Id,
                ParsedGameInfo = decision.RemoteGame.ParsedGameInfo,
                Release = decision.RemoteGame.Release,
                Title = decision.RemoteGame.Release.Title,
                Added = DateTime.UtcNow,
                Reason = reason,
                AdditionalInfo = new PendingReleaseAdditionalInfo
                {
                    PlatformMatchType = decision.RemoteGame.PlatformMatchType,
                    ReleaseSource = decision.RemoteGame.ReleaseSource
                }
            });

            _eventAggregator.PublishEvent(new PendingReleasesUpdatedEvent());
        }

        private void Delete(PendingRelease pendingRelease)
        {
            _repository.Delete(pendingRelease);
            _eventAggregator.PublishEvent(new PendingReleasesUpdatedEvent());
        }

        private int GetDelay(RemoteGame remoteGame)
        {
            return _configService.MinimumAge;
        }

        private void RemoveGrabbed(RemoteGame remoteGame)
        {
            var pendingReleases = GetPendingReleases(remoteGame.Series.Id);
            var episodeIds = remoteGame.Episodes.Select(e => e.Id);

            var existingReports = pendingReleases.Where(r => r.RemoteGame.Episodes.Select(e => e.Id)
                                                             .Intersect(episodeIds)
                                                             .Any())
                                                             .ToList();

            if (existingReports.Empty())
            {
                return;
            }

            var profile = remoteGame.Series?.QualityProfile?.Value;
            var comparer = profile != null && profile.Items.Any()
                ? new QualityModelComparer(profile)
                : QualityModelComparer.Default;

            foreach (var existingReport in existingReports)
            {
                var compare = comparer.Compare(remoteGame.ParsedGameInfo.Quality,
                                              existingReport.RemoteGame.ParsedGameInfo.Quality);

                // Only remove lower/equal quality pending releases
                // It is safer to retry these releases on the next round than remove it and try to re-add it (if its still in the feed)
                if (compare >= 0)
                {
                    _logger.Debug("Removing previously pending release, as it was grabbed.");
                    Delete(existingReport);
                }
            }
        }

        private void RemoveRejected(List<DownloadDecision> rejected)
        {
            _logger.Debug("Removing failed releases from pending");
            var pending = GetPendingReleases();

            foreach (var rejectedRelease in rejected)
            {
                var matching = pending.Where(MatchingReleasePredicate(rejectedRelease.RemoteGame.Release));

                foreach (var pendingRelease in matching)
                {
                    _logger.Debug("Removing previously pending release, as it has now been rejected.");
                    Delete(pendingRelease);
                }
            }
        }

        private PendingRelease FindPendingRelease(int queueId)
        {
            return GetPendingReleases().FirstOrDefault(p => GetQueueId(p) == queueId);
        }

        private PendingRelease FindPendingReleaseObsolete(int queueId)
        {
            return GetPendingReleases().FirstOrDefault(p => p.RemoteGame.Episodes.Any(e => queueId == GetQueueId(p, e)));
        }

        private int GetQueueId(PendingRelease pendingRelease)
        {
            return HashConverter.GetHashInt31(string.Format("pending-{0}", pendingRelease.Id));
        }

        private int GetQueueId(PendingRelease pendingRelease, Game episode)
        {
            return HashConverter.GetHashInt31(string.Format("pending-{0}-ep{1}", pendingRelease.Id, episode?.Id ?? 0));
        }

        private int PrioritizeDownloadProtocol(Platform series, DownloadProtocol downloadProtocol)
        {
            return downloadProtocol switch
            {
                DownloadProtocol.Http => 0,
                DownloadProtocol.Torrent => 1,
                _ => 2
            };
        }

        private void UpdatePendingReleases()
        {
            _pendingReleases = IncludeRemoteEpisodes(_repository.All().ToList());
        }

        public void Handle(PlatformEditedEvent message)
        {
            UpdatePendingReleases();
        }

        public void Handle(PlatformUpdatedEvent message)
        {
            UpdatePendingReleases();
        }

        public void Handle(PlatformDeletedEvent message)
        {
            _repository.DeleteBySeriesIds(message.Series.Select(m => m.Id).ToList());
            UpdatePendingReleases();
        }

        public void Handle(GameGrabbedEvent message)
        {
            RemoveGrabbed(message.Episode);
            UpdatePendingReleases();
        }

        public void Handle(RssSyncCompleteEvent message)
        {
            RemoveRejected(message.ProcessedDecisions.Rejected);
            UpdatePendingReleases();
        }

        public void Handle(QualityProfileUpdatedEvent message)
        {
            UpdatePendingReleases();
        }

        public void Handle(ApplicationStartedEvent message)
        {
            UpdatePendingReleases();
        }

        public void Handle(ConfigSavedEvent message)
        {
            UpdatePendingReleases();
        }

        private static Func<PendingRelease, bool> MatchingReleasePredicate(ReleaseInfo release)
        {
            return p => p.Title == release.Title &&
                        p.Release.PublishDate == release.PublishDate &&
                        p.Release.Indexer == release.Indexer;
        }
    }
}
