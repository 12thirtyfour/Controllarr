using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Dat.Events;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.HealthCheck;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using Controllarr.Core.Qualities;
using Controllarr.Core.ThingiProvider;
using Controllarr.Core.Update.History.Events;
using NLog;

namespace Controllarr.Core.Notifications
{
    public class NotificationService
        : IHandle<GameGrabbedEvent>,
          IHandle<GameImportedEvent>,
          IHandle<DownloadCompletedEvent>,
          IHandle<UntrackedDownloadCompletedEvent>,
          IHandle<PlatformRenamedEvent>,
          IHandle<PlatformAddCompletedEvent>,
          IHandle<PlatformDeletedEvent>,
          IHandle<RomFileDeletedEvent>,
          IHandle<HealthCheckFailedEvent>,
          IHandle<HealthCheckRestoredEvent>,
          IHandle<UpdateInstalledEvent>,
          IHandle<ManualInteractionRequiredEvent>,
          IHandle<DatDatabaseUpdatedEvent>,
          IHandleAsync<DeleteCompletedEvent>,
          IHandleAsync<DownloadsProcessedEvent>,
          IHandleAsync<RenameCompletedEvent>,
          IHandleAsync<HealthCheckCompleteEvent>
    {
        private readonly INotificationFactory _notificationFactory;
        private readonly INotificationStatusService _notificationStatusService;
        private readonly Logger _logger;

        public NotificationService(INotificationFactory notificationFactory, INotificationStatusService notificationStatusService, Logger logger)
        {
            _notificationFactory = notificationFactory;
            _notificationStatusService = notificationStatusService;
            _logger = logger;
        }

        private string GetMessage(Platform series, List<Game> episodes, QualityModel quality)
        {
            var qualityString = GetQualityString(quality);

            if (episodes == null || episodes.Empty())
            {
                return $"{series.Title} [{qualityString}]";
            }

            var regionName = RegionHelper.GetRegionName(episodes.First().RegionNumber);
            var gameTitles = string.Join(" + ", episodes.Select(e => e.Title).Where(t => t.IsNotNullOrWhiteSpace()).Distinct(StringComparer.OrdinalIgnoreCase));

            if (gameTitles.IsNullOrWhiteSpace())
            {
                return $"{series.Title} ({regionName}) [{qualityString}]";
            }

            return $"{series.Title} ({regionName}) - {gameTitles} [{qualityString}]";
        }

        private string GetFullRegionMessage(Platform series, int regionNumber, QualityModel quality)
        {
            var qualityString = GetQualityString(quality);
            var regionName = RegionHelper.GetRegionName(regionNumber);

            return $"{series.Title} - {regionName} Collection [{qualityString}]";
        }

        private string GetQualityString(QualityModel quality)
        {
            var qualityString = quality?.Quality?.Name ?? quality?.Quality?.ToString() ?? "Unknown";

            if (quality?.Revision?.Version > 1)
            {
                qualityString += $" Rev {quality.Revision.Version}";
            }

            return qualityString;
        }

        private bool ShouldHandleSeries(ProviderDefinition definition, Platform series)
        {
            if (definition.Tags.Empty())
            {
                _logger.Debug("No tags set for this notification.");
                return true;
            }

            if (series == null)
            {
                _logger.Debug("{0} has tags but the platform is unknown. Notification will not be sent", definition.Name);
                return false;
            }

            if (definition.Tags.Intersect(series.Tags).Any())
            {
                _logger.Debug("Notification and platform have one or more intersecting tags.");
                return true;
            }

            _logger.Debug("{0} does not have any intersecting tags with {1}. Notification will not be sent.", definition.Name, series.Title);
            return false;
        }

        private bool ShouldHandleHealthFailure(HealthCheck.HealthCheck healthCheck, bool includeWarnings)
        {
            if (healthCheck.Type == HealthCheckResult.Error)
            {
                return true;
            }

            if (healthCheck.Type == HealthCheckResult.Warning && includeWarnings)
            {
                return true;
            }

            return false;
        }

        public void Handle(GameGrabbedEvent message)
        {
            var grabMessage = new GrabMessage
            {
                Message = GetMessage(message.Episode.Series, message.Episode.Episodes, message.Episode.ParsedGameInfo.Quality),
                Series = message.Episode.Series,
                Quality = message.Episode.ParsedGameInfo.Quality,
                Episode = message.Episode,
                DownloadClientType = message.DownloadClient,
                DownloadClientName = message.DownloadClientName,
                DownloadId = message.DownloadId
            };

            foreach (var notification in _notificationFactory.OnGrabEnabled())
            {
                try
                {
                    if (!ShouldHandleSeries(notification.Definition, message.Episode.Series))
                    {
                        continue;
                    }

                    notification.OnGrab(grabMessage);
                    _notificationStatusService.RecordSuccess(notification.Definition.Id);
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Error(ex, "Unable to send OnGrab notification to {0}", notification.Definition.Name);
                }
            }
        }

        public void Handle(GameImportedEvent message)
        {
            if (!message.NewDownload)
            {
                return;
            }

            var downloadMessage = new DownloadMessage
            {
                Message = GetMessage(message.EpisodeInfo.Series, message.EpisodeInfo.Episodes, message.EpisodeInfo.Quality),
                Series = message.EpisodeInfo.Series,
                EpisodeInfo = message.EpisodeInfo,
                RomFile = message.ImportedEpisode,
                OldFiles = message.OldFiles,
                SourcePath = message.EpisodeInfo.Path,
                DownloadClientInfo = message.DownloadClientInfo,
                DownloadId = message.DownloadId,
                Release = message.EpisodeInfo.Release
            };

            foreach (var notification in _notificationFactory.OnDownloadEnabled())
            {
                try
                {
                    if (ShouldHandleSeries(notification.Definition, message.EpisodeInfo.Series))
                    {
                        if (downloadMessage.OldFiles.Empty() || ((NotificationDefinition)notification.Definition).OnUpgrade)
                        {
                            notification.OnDownload(downloadMessage);
                            _notificationStatusService.RecordSuccess(notification.Definition.Id);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnDownload notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(DownloadCompletedEvent message)
        {
            var series = message.TrackedDownload.RemoteGame.Series;
            var episodes = message.TrackedDownload.RemoteGame.Episodes;
            var parsedGameInfo = message.TrackedDownload.RemoteGame.ParsedGameInfo;
            var romFiles = message.RomFiles?.Where(e => e != null).ToList() ?? new List<RomFile>();
            if (romFiles.Count == 0)
            {
                _logger.Debug("Skipping Import Complete notification for '{0}' because no new ROM files were imported.", message.TrackedDownload?.DownloadItem?.Title);
                return;
            }

            var importedGames = romFiles
                .SelectMany(f => f.Games?.Value ?? Enumerable.Empty<Game>())
                .Where(g => g != null)
                .ToList();
            var effectiveEpisodes = importedGames.Count > 0 ? importedGames : episodes;

            var destinationPaths = romFiles
                .Where(e => e.RelativePath.IsNotNullOrWhiteSpace() || e.Path.IsNotNullOrWhiteSpace())
                .Select(e => e.RelativePath.IsNotNullOrWhiteSpace() && series?.Path.IsNotNullOrWhiteSpace() == true
                    ? Path.Join(series.Path, e.RelativePath)
                    : e.Path)
                .ToList();

            var downloadMessage = new ImportCompleteMessage
            {
                Message = parsedGameInfo?.FullSeason == true && effectiveEpisodes?.Any() == true
                    ? GetFullRegionMessage(series, effectiveEpisodes.First().RegionNumber, parsedGameInfo.Quality)
                    : GetMessage(series, effectiveEpisodes, parsedGameInfo?.Quality),
                Series = series,
                Episodes = effectiveEpisodes,
                RomFiles = romFiles,
                DownloadClientInfo = message.TrackedDownload.DownloadItem.DownloadClientInfo,
                DownloadId = message.TrackedDownload.DownloadItem.DownloadId,
                Release = message.Release,
                SourcePath = message.TrackedDownload.DownloadItem.OutputPath.FullPath,
                DestinationPath = destinationPaths.Any() ? destinationPaths.GetLongestCommonPath() : series?.Path,
                ReleaseGroup = parsedGameInfo?.ReleaseGroup,
                ReleaseQuality = parsedGameInfo?.Quality
            };

            foreach (var notification in _notificationFactory.OnImportCompleteEnabled())
            {
                try
                {
                    if (ShouldHandleSeries(notification.Definition, series))
                    {
                        if (((NotificationDefinition)notification.Definition).OnImportComplete)
                        {
                            notification.OnImportComplete(downloadMessage);
                            _notificationStatusService.RecordSuccess(notification.Definition.Id);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnImportComplete notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(UntrackedDownloadCompletedEvent message)
        {
            var series = message.Series;
            var episodes = message.Episodes;
            var parsedGameInfo = message.ParsedGameInfo;
            var romFiles = message.RomFiles?.Where(e => e != null).ToList() ?? new List<RomFile>();
            if (romFiles.Count == 0)
            {
                _logger.Debug("Skipping Import Complete notification for '{0}' because no new ROM files were imported.", message.SourcePath ?? message.Series?.Title);
                return;
            }

            var importedGames = romFiles
                .SelectMany(f => f.Games?.Value ?? Enumerable.Empty<Game>())
                .Where(g => g != null)
                .ToList();
            var effectiveEpisodes = importedGames.Count > 0 ? importedGames : episodes;

            var destinationPaths = romFiles
                .Where(e => e.RelativePath.IsNotNullOrWhiteSpace() || e.Path.IsNotNullOrWhiteSpace())
                .Select(e => e.RelativePath.IsNotNullOrWhiteSpace() && series?.Path.IsNotNullOrWhiteSpace() == true
                    ? Path.Join(series.Path, e.RelativePath)
                    : e.Path)
                .ToList();

            var downloadMessage = new ImportCompleteMessage
            {
                Message = parsedGameInfo?.FullSeason == true && effectiveEpisodes?.Any() == true
                    ? GetFullRegionMessage(series, effectiveEpisodes.First().RegionNumber, parsedGameInfo.Quality)
                    : GetMessage(series, effectiveEpisodes, parsedGameInfo?.Quality),
                Series = series,
                Episodes = effectiveEpisodes,
                RomFiles = romFiles,
                SourcePath = message.SourcePath,
                SourceTitle = parsedGameInfo?.ReleaseTitle,
                DestinationPath = destinationPaths.Any() ? destinationPaths.GetLongestCommonPath() : series?.Path,
                ReleaseGroup = parsedGameInfo?.ReleaseGroup,
                ReleaseQuality = parsedGameInfo?.Quality
            };

            foreach (var notification in _notificationFactory.OnImportCompleteEnabled())
            {
                try
                {
                    if (ShouldHandleSeries(notification.Definition, series))
                    {
                        if (((NotificationDefinition)notification.Definition).OnImportComplete)
                        {
                            notification.OnImportComplete(downloadMessage);
                            _notificationStatusService.RecordSuccess(notification.Definition.Id);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnImportComplete notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(PlatformRenamedEvent message)
        {
            foreach (var notification in _notificationFactory.OnRenameEnabled())
            {
                try
                {
                    if (ShouldHandleSeries(notification.Definition, message.Series))
                    {
                        notification.OnRename(message.Series, message.RenamedFiles);
                        _notificationStatusService.RecordSuccess(notification.Definition.Id);
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnRename notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(UpdateInstalledEvent message)
        {
            var updateMessage = new ApplicationUpdateMessage();
            updateMessage.Message = $"Controllarr updated from {message.PreviousVerison.ToString()} to {message.NewVersion.ToString()}";
            updateMessage.PreviousVersion = message.PreviousVerison;
            updateMessage.NewVersion = message.NewVersion;

            foreach (var notification in _notificationFactory.OnApplicationUpdateEnabled())
            {
                try
                {
                    notification.OnApplicationUpdate(updateMessage);
                    _notificationStatusService.RecordSuccess(notification.Definition.Id);
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnApplicationUpdate notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(ManualInteractionRequiredEvent message)
        {
            var series = message.Episode?.Series;
            var mess = "";

            if (series != null)
            {
                mess = GetMessage(series, message.Episode.Episodes, message.Episode.ParsedGameInfo.Quality);
            }

            if (mess.IsNullOrWhiteSpace() && message.TrackedDownload.DownloadItem != null)
            {
                mess = message.TrackedDownload.DownloadItem.Title;
            }

            if (mess.IsNullOrWhiteSpace())
            {
                return;
            }

            var manualInteractionMessage = new ManualInteractionRequiredMessage
            {
                Message = mess,
                Series = series,
                Quality = message.Episode?.ParsedGameInfo?.Quality,
                Episode = message.Episode,
                TrackedDownload = message.TrackedDownload,
                DownloadClientInfo = message.TrackedDownload.DownloadItem?.DownloadClientInfo,
                DownloadId = message.TrackedDownload.DownloadItem?.DownloadId,
                Release = message.Release
            };

            foreach (var notification in _notificationFactory.OnManualInteractionEnabled())
            {
                try
                {
                    if (!ShouldHandleSeries(notification.Definition, message.Episode?.Series))
                    {
                        continue;
                    }

                    notification.OnManualInteractionRequired(manualInteractionMessage);
                    _notificationStatusService.RecordSuccess(notification.Definition.Id);
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Error(ex, "Unable to send OnManualInteractionRequired notification to {0}", notification.Definition.Name);
                }
            }
        }

        public void Handle(RomFileDeletedEvent message)
        {
            if (message.RomFile.Games.Value.Empty())
            {
                _logger.Trace("Skipping notification for deleted file without a game (game metadata was removed)");

                return;
            }

            var deleteMessage = new GameDeleteMessage();
            deleteMessage.Message = GetMessage(message.RomFile.Platform, message.RomFile.Games, message.RomFile.Quality);
            deleteMessage.Series = message.RomFile.Platform;
            deleteMessage.RomFile = message.RomFile;
            deleteMessage.Reason = message.Reason;

            foreach (var notification in _notificationFactory.OnEpisodeFileDeleteEnabled())
            {
                try
                {
                    if (message.Reason != MediaFiles.DeleteMediaFileReason.Upgrade || ((NotificationDefinition)notification.Definition).OnEpisodeFileDeleteForUpgrade)
                    {
                        if (ShouldHandleSeries(notification.Definition, deleteMessage.RomFile.Platform))
                        {
                            notification.OnEpisodeFileDelete(deleteMessage);
                            _notificationStatusService.RecordSuccess(notification.Definition.Id);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnEpisodeFileDelete notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(PlatformAddCompletedEvent message)
        {
            var series = message.Series;
            var addMessage = new PlatformAddMessage
            {
                Series = series,
                Message = series.Title
            };

            foreach (var notification in _notificationFactory.OnSeriesAddEnabled())
            {
                try
                {
                    if (ShouldHandleSeries(notification.Definition, series))
                    {
                        notification.OnSeriesAdd(addMessage);
                        _notificationStatusService.RecordSuccess(notification.Definition.Id);
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnSeriesAdd notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(PlatformDeletedEvent message)
        {
            foreach (var series in message.Series)
            {
                var deleteMessage = new PlatformDeleteMessage(series, message.DeleteFiles);

                foreach (var notification in _notificationFactory.OnSeriesDeleteEnabled())
                {
                    try
                    {
                        if (ShouldHandleSeries(notification.Definition, deleteMessage.Series))
                        {
                            notification.OnSeriesDelete(deleteMessage);
                            _notificationStatusService.RecordSuccess(notification.Definition.Id);
                        }
                    }
                    catch (Exception ex)
                    {
                        _notificationStatusService.RecordFailure(notification.Definition.Id);
                        _logger.Warn(ex, "Unable to send OnSeriesDelete notification to: " + notification.Definition.Name);
                    }
                }
            }
        }

        public void Handle(HealthCheckFailedEvent message)
        {
            // Don't send health check notifications during the start up grace period,
            // once that duration expires they they'll be retested and fired off if necessary.

            if (message.IsInStartupGracePeriod)
            {
                return;
            }

            foreach (var notification in _notificationFactory.OnHealthIssueEnabled())
            {
                try
                {
                    if (ShouldHandleHealthFailure(message.HealthCheck, ((NotificationDefinition)notification.Definition).IncludeHealthWarnings))
                    {
                        notification.OnHealthIssue(message.HealthCheck);
                        _notificationStatusService.RecordSuccess(notification.Definition.Id);
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnHealthIssue notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(HealthCheckRestoredEvent message)
        {
            if (message.IsInStartupGracePeriod)
            {
                return;
            }

            foreach (var notification in _notificationFactory.OnHealthRestoredEnabled())
            {
                try
                {
                    if (ShouldHandleHealthFailure(message.PreviousCheck, ((NotificationDefinition)notification.Definition).IncludeHealthWarnings))
                    {
                        notification.OnHealthRestored(message.PreviousCheck);
                        _notificationStatusService.RecordSuccess(notification.Definition.Id);
                    }
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnHealthRestored notification to: " + notification.Definition.Name);
                }
            }
        }

        public void Handle(DatDatabaseUpdatedEvent message)
        {
            var datName = message.DatFile?.Name ?? "Unknown DAT";
            var datMessage = new DatCatalogUpdateMessage
            {
                DatName = datName,
                EntryCount = message.EntryCount,
                Message = $"DAT catalog updated: {datName} ({message.EntryCount:N0} entries)"
            };

            foreach (var notification in _notificationFactory.OnDatCatalogUpdateEnabled())
            {
                try
                {
                    notification.OnDatCatalogUpdate(datMessage);
                    _notificationStatusService.RecordSuccess(notification.Definition.Id);
                }
                catch (Exception ex)
                {
                    _notificationStatusService.RecordFailure(notification.Definition.Id);
                    _logger.Warn(ex, "Unable to send OnDatCatalogUpdate notification to: " + notification.Definition.Name);
                }
            }
        }

        public void HandleAsync(DeleteCompletedEvent message)
        {
            ProcessQueue();
        }

        public void HandleAsync(DownloadsProcessedEvent message)
        {
            ProcessQueue();
        }

        public void HandleAsync(RenameCompletedEvent message)
        {
            ProcessQueue();
        }

        public void HandleAsync(HealthCheckCompleteEvent message)
        {
            ProcessQueue();
        }

        private void ProcessQueue()
        {
            foreach (var notification in _notificationFactory.GetAvailableProviders())
            {
                try
                {
                    notification.ProcessQueue();
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to process notification queue for " + notification.Definition.Name);
                }
            }
        }
    }
}
