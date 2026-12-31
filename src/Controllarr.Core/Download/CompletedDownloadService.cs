using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.History;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Queue;
using NLog;

namespace Controllarr.Core.Download
{
    public interface ICompletedDownloadService
    {
        void Check(TrackedDownload trackedDownload);
        void Import(TrackedDownload trackedDownload);
        bool VerifyImport(TrackedDownload trackedDownload, List<ImportResult> importResults);
    }

    public class CompletedDownloadService : ICompletedDownloadService
    {
        private const int MaxDetailedStatusMessages = 20;

        private readonly IEventAggregator _eventAggregator;
        private readonly IHistoryService _historyService;
        private readonly IProvideImportItemService _provideImportItemService;
        private readonly IDownloadedGamesImportService _downloadedGamesImportService;
        private readonly IParsingService _parsingService;
        private readonly IPlatformService _seriesService;
        private readonly ITrackedDownloadAlreadyImported _trackedDownloadAlreadyImported;
        private readonly IGameService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IRejectedImportService _rejectedImportService;
        private readonly IRejectedFileExtensionService _rejectedFileExtensionService;
        private readonly IProvideDownloadClient _downloadClientProvider;
        private readonly IFailedDownloadService _failedDownloadService;
        private readonly IImportActivityService _importActivityService;
        private readonly IDiskProvider _diskProvider;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IRomIntakePipeline _romIntakePipeline;
        private readonly Logger _logger;

        public CompletedDownloadService(IEventAggregator eventAggregator,
                                        IHistoryService historyService,
                                        IProvideImportItemService provideImportItemService,
                                        IDownloadedGamesImportService downloadedGamesImportService,
                                        IParsingService parsingService,
                                        IPlatformService seriesService,
                                        ITrackedDownloadAlreadyImported trackedDownloadAlreadyImported,
                                        IGameService episodeService,
                                        IMediaFileService mediaFileService,
                                        IRejectedImportService rejectedImportService,
                                        IRejectedFileExtensionService rejectedFileExtensionService,
                                        IProvideDownloadClient downloadClientProvider,
                                        IFailedDownloadService failedDownloadService,
                                        Logger logger,
                                        IRomIntakePipeline romIntakePipeline,
                                        IImportActivityService importActivityService = null,
                                        IDiskProvider diskProvider = null,
                                        IManageCommandQueue commandQueueManager = null)
        {
            Ensure.That(romIntakePipeline, () => romIntakePipeline).IsNotNull();

            _eventAggregator = eventAggregator;
            _historyService = historyService;
            _provideImportItemService = provideImportItemService;
            _downloadedGamesImportService = downloadedGamesImportService;
            _parsingService = parsingService;
            _seriesService = seriesService;
            _trackedDownloadAlreadyImported = trackedDownloadAlreadyImported;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _rejectedImportService = rejectedImportService;
            _rejectedFileExtensionService = rejectedFileExtensionService;
            _downloadClientProvider = downloadClientProvider;
            _failedDownloadService = failedDownloadService;
            _romIntakePipeline = romIntakePipeline;
            _importActivityService = importActivityService;
            _diskProvider = diskProvider;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        public void Check(TrackedDownload trackedDownload)
        {
            if (trackedDownload.DownloadItem.Status != DownloadItemStatus.Completed)
            {
                return;
            }

            SetImportItem(trackedDownload);

            // Only process tracked downloads that are still downloading or have been blocked for importing due to an issue with matching
            if (trackedDownload.State != TrackedDownloadState.Downloading && trackedDownload.State != TrackedDownloadState.ImportBlocked)
            {
                return;
            }

            if (trackedDownload.State == TrackedDownloadState.ImportBlocked &&
                _diskProvider != null &&
                trackedDownload.ImportItem?.OutputPath != null &&
                !trackedDownload.ImportItem.OutputPath.IsEmpty)
            {
                var fullPath = trackedDownload.ImportItem.OutputPath.FullPath;
                if (!_diskProvider.FileExists(fullPath) && !_diskProvider.FolderExists(fullPath))
                {
                    _logger.Debug("Previously blocked download '{0}' at '{1}' no longer exists on disk; ignoring.", trackedDownload.DownloadItem.Title, fullPath);
                    trackedDownload.State = TrackedDownloadState.Ignored;
                    return;
                }
            }

            if (trackedDownload.State == TrackedDownloadState.ImportBlocked &&
                trackedDownload.IsImportBlockedDeterministic)
            {
                var currentWriteTimeUtc = GetOutputLastWriteTimeUtc(trackedDownload);
                if (!currentWriteTimeUtc.HasValue ||
                    !trackedDownload.BlockedOutputWriteTimeUtc.HasValue ||
                    currentWriteTimeUtc.Value == trackedDownload.BlockedOutputWriteTimeUtc.Value)
                {
                    return;
                }

                _logger.Debug("Output path for previously blocked download '{0}' changed on disk; scheduling import recheck.", trackedDownload.DownloadItem.Title);
                trackedDownload.IsImportBlockedDeterministic = false;
                trackedDownload.BlockedOutputWriteTimeUtc = null;
            }

            if (trackedDownload.State == TrackedDownloadState.ImportBlocked &&
                trackedDownload.LastImportAttempt.HasValue &&
                DateTime.UtcNow - trackedDownload.LastImportAttempt.Value < TimeSpan.FromMinutes(5))
            {
                return;
            }

            var grabbedHistories = _historyService.FindByDownloadId(trackedDownload.DownloadItem.DownloadId).Where(h => h.EventType == GameHistoryEventType.Grabbed).ToList();
            var historyItem = grabbedHistories.MaxBy(h => h.Date);

            if (historyItem == null && trackedDownload.DownloadItem.Category.IsNullOrWhiteSpace())
            {
                trackedDownload.Warn("Download wasn't grabbed by Controllarr and not in a category, Skipping.");
                return;
            }

            if (!ValidatePath(trackedDownload))
            {
                return;
            }

            var series = _parsingService.GetSeries(trackedDownload.DownloadItem.Title);

            if (series == null)
            {
                if (historyItem != null)
                {
                    series = _seriesService.GetSeries(historyItem.PlatformId);
                }

                if (series == null && historyItem == null)
                {
                    series = _romIntakePipeline.IdentifyPlatformForPath(trackedDownload.ImportItem.OutputPath.FullPath);
                    if (series != null)
                    {
                        _logger.Info("Resolved completed download '{0}' to platform '{1}' via DAT hash match", trackedDownload.DownloadItem.Title, series.Title);
                        trackedDownload.RemoteGame ??= new RemoteGame
                        {
                            Series = series,
                            Episodes = new List<Game>()
                        };
                        trackedDownload.RemoteGame.Series ??= series;
                    }
                }

                if (series == null)
                {
                    trackedDownload.Warn("Platform title mismatch; automatic import is not possible. Check the download troubleshooting entry on the wiki for common causes.");
                    SetStateToImportBlocked(trackedDownload);

                    return;
                }

                if (historyItem != null)
                {
                    Enum.TryParse(historyItem.Data.GetValueOrDefault(GameHistory.SERIES_MATCH_TYPE, PlatformMatchType.Unknown.ToString()), out PlatformMatchType platformMatchType);
                    Enum.TryParse(historyItem.Data.GetValueOrDefault(GameHistory.RELEASE_SOURCE, ReleaseSourceType.Unknown.ToString()), out ReleaseSourceType releaseSource);

                    // Show a warning if the release was matched by ID and the source is not interactive search
                    if (platformMatchType == PlatformMatchType.Id && releaseSource != ReleaseSourceType.InteractiveSearch)
                    {
                        trackedDownload.Warn("Found matching platform via grab history, but release was matched to platform by ID. Automatic import is not possible. See the FAQ for details.");
                        SetStateToImportBlocked(trackedDownload);

                        return;
                    }
                }
            }

            trackedDownload.State = TrackedDownloadState.ImportPending;
        }

        public void Import(TrackedDownload trackedDownload)
        {
            trackedDownload.LastImportAttempt = DateTime.UtcNow;
            trackedDownload.IsImportBlockedDeterministic = false;
            trackedDownload.BlockedOutputWriteTimeUtc = null;
            SetImportItem(trackedDownload);

            if (!ValidatePath(trackedDownload))
            {
                return;
            }

            if (trackedDownload.RemoteGame == null)
            {
                trackedDownload.Warn("Unable to parse download, automatic import is not possible.");
                SetStateToImportBlocked(trackedDownload);

                return;
            }

            trackedDownload.State = TrackedDownloadState.Importing;

            var outputPath = trackedDownload.ImportItem.OutputPath.FullPath;
            List<ImportResult> importResults;

            using (_importActivityService?.BeginDownloadScope(trackedDownload.DownloadItem.DownloadId))
            {
                _importActivityService?.SetActivity(trackedDownload.DownloadItem.DownloadId, "Importing...");
                try
                {
                    importResults = _downloadedGamesImportService.ProcessPath(outputPath,
                        ImportMode.Auto,
                        trackedDownload.RemoteGame.Series,
                        trackedDownload.ImportItem);
                }
                finally
                {
                    trackedDownload.LastImportAttempt = DateTime.UtcNow;
                    _importActivityService?.ClearActivity(trackedDownload.DownloadItem.DownloadId);
                }
            }

            if (VerifyImport(trackedDownload, importResults))
            {
                return;
            }

            trackedDownload.State = TrackedDownloadState.ImportPending;

            if (importResults.Empty())
            {
                if (ProcessRejectedDownloadClientFiles(trackedDownload))
                {
                    return;
                }

                var msg = string.Format("No files found are eligible for import in {0}", outputPath);
                trackedDownload.Warn(msg);
                _failedDownloadService.MarkAsFailed(trackedDownload, msg, $"{BuildInfo.AppName} Failed Download Handling");

                return;
            }

            if (importResults.Count == 1)
            {
                var firstResult = importResults.First();

                if (_rejectedImportService.Process(trackedDownload, firstResult))
                {
                    if (trackedDownload.State != TrackedDownloadState.FailedPending)
                    {
                        SetStateToImportBlocked(trackedDownload, isDeterministicBlock: !IsTransientImportRejection(firstResult));
                    }

                    return;
                }

                if (firstResult.ImportDecision.Rejections.FirstOrDefault()?.Reason == ImportRejectionReason.MultiRegion)
                {
                    trackedDownload.Warn(new TrackedDownloadStatusMessage(trackedDownload.DownloadItem.Title, firstResult.Errors));
                    SetStateToImportBlocked(trackedDownload, isDeterministicBlock: true);
                    return;
                }
            }
            else if (importResults.Count > 1 &&
                     importResults.All(r => (r.Result == ImportResultType.Rejected &&
                                             r.ImportDecision?.Rejections != null &&
                                             r.ImportDecision.Rejections.Any(rej => IsAutoFailRejectionReason(rej.Reason))) ||
                                            IsBundledBiosCompanionFile(r.ImportDecision?.LocalEpisode?.Path)) &&
                     importResults.Any(r => !IsBundledBiosCompanionFile(r.ImportDecision?.LocalEpisode?.Path)))
            {
                var firstRejected = importResults.First(r => !IsBundledBiosCompanionFile(r.ImportDecision?.LocalEpisode?.Path));
                if (_rejectedImportService.Process(trackedDownload, firstRejected) &&
                    trackedDownload.State == TrackedDownloadState.FailedPending)
                {
                    return;
                }
            }
            else if (importResults.Count > 1 &&
                     !importResults.Any(r => r.Result == ImportResultType.Imported) &&
                     !importResults.Any(r => r.ImportDecision?.Rejections?.Any(rej =>
                         rej.Reason == ImportRejectionReason.UnmonitoredDatMatch ||
                         rej.Reason == ImportRejectionReason.MultiRegion) == true))
            {
                var autoFailResult = importResults.FirstOrDefault(r =>
                    r.Result == ImportResultType.Rejected &&
                    r.ImportDecision?.Rejections?.Any(rej => rej.Reason == ImportRejectionReason.DuplicateLibraryHash) == true)
                    ?? importResults.FirstOrDefault(r =>
                        r.Result == ImportResultType.Rejected &&
                        r.ImportDecision?.Rejections?.Any(rej => IsAutoFailRejectionReason(rej.Reason)) == true);

                if (autoFailResult != null &&
                    _rejectedImportService.Process(trackedDownload, autoFailResult) &&
                    trackedDownload.State == TrackedDownloadState.FailedPending)
                {
                    return;
                }
            }

            var statusMessages = new List<TrackedDownloadStatusMessage>
                                 {
                                    new TrackedDownloadStatusMessage("One or more games expected in this release were not imported or missing from the release", new List<string>())
                                 };

            if (importResults.Any(c => c.Result != ImportResultType.Imported))
            {
                var nonImportedItems = importResults
                    .Where(v => v.Result != ImportResultType.Imported && v.ImportDecision?.LocalEpisode != null)
                    .OrderBy(v => v.ImportDecision.LocalEpisode.Path)
                    .ToList();

                statusMessages.AddRange(
                    nonImportedItems
                        .Take(MaxDetailedStatusMessages)
                        .Select(v =>
                            new TrackedDownloadStatusMessage(Path.GetFileName(v.ImportDecision.LocalEpisode.Path),
                                v.Errors)));

                if (nonImportedItems.Count > MaxDetailedStatusMessages)
                {
                    var omitted = nonImportedItems.Skip(MaxDetailedStatusMessages).ToList();
                    var summaryReasons = omitted
                        .SelectMany(v => v.ImportDecision?.Rejections?.Any() == true
                            ? v.ImportDecision.Rejections.Select(r => r.Reason.ToString())
                            : (v.Errors?.Any() == true ? new[] { v.Errors.First() } : new[] { "Skipped" }))
                        .GroupBy(r => r, StringComparer.OrdinalIgnoreCase)
                        .OrderByDescending(g => g.Count())
                        .Take(5)
                        .Select(g => $"{g.Count()}x {g.Key}")
                        .ConcatToString(", ");

                    statusMessages.Add(new TrackedDownloadStatusMessage(
                        $"... and {omitted.Count} additional skipped/rejected file(s)",
                        new List<string> { summaryReasons }));
                }
            }

            if (statusMessages.Any())
            {
                var isDeterministicBlock = importResults.Any() && !importResults.Any(IsTransientImportRejection);
                trackedDownload.Warn(statusMessages.ToArray());
                SetStateToImportBlocked(trackedDownload, isDeterministicBlock);
            }
        }

        public bool VerifyImport(TrackedDownload trackedDownload, List<ImportResult> importResults)
        {
            var isCollectionDownload = trackedDownload.RemoteGame?.ParsedGameInfo?.FullSeason == true ||
                                       trackedDownload.RemoteGame?.ParsedRomInfo?.IsFullSetArchive == true;

            var allEpisodesImported = importResults.Where(c => c.Result == ImportResultType.Imported)
                                                   .SelectMany(c => c.ImportDecision.LocalEpisode.Episodes)
                                                   .Count() >= Math.Max(1,
                                          trackedDownload.RemoteGame.Episodes.Count);

            if (!allEpisodesImported &&
                isCollectionDownload &&
                importResults.Any(c => c.Result == ImportResultType.Imported) &&
                !importResults.Any(c => c.Result == ImportResultType.Rejected && !IsCollectionSkippableRejection(c)))
            {
                allEpisodesImported = true;
            }

            if (!allEpisodesImported &&
                importResults.Any() &&
                importResults.All(c => c.Result == ImportResultType.Imported) &&
                importResults.SelectMany(c => c.ImportDecision?.LocalEpisode?.Episodes ?? Enumerable.Empty<Game>()).Any())
            {
                allEpisodesImported = true;
            }

            if (!allEpisodesImported && importResults.Any())
            {
                var hasImportedGame = importResults.Any(c =>
                    c.Result == ImportResultType.Imported &&
                    c.ImportDecision?.LocalEpisode?.Episodes?.Any() == true);

                var hasAlreadyImportedGame = importResults.Any(c =>
                    c.Result != ImportResultType.Imported &&
                    ((c.ImportDecision?.Rejections?.Any(r => r.Reason == ImportRejectionReason.GameAlreadyImported) == true) ||
                     (c.ImportDecision?.Rejections?.Any(r => r.Reason == ImportRejectionReason.DuplicateLibraryHash) == true &&
                      c.ImportDecision?.LocalEpisode?.Episodes?.Any() == true &&
                      c.ImportDecision.LocalEpisode.Episodes.All(e => e.HasFile))));

                var allRemainingRejectionsSkippable = importResults
                    .Where(c => c.Result != ImportResultType.Imported)
                    .All(IsCollectionSkippableRejection);

                if ((hasImportedGame || hasAlreadyImportedGame) && allRemainingRejectionsSkippable)
                {
                    allEpisodesImported = true;
                }
            }

            var historyItems = _historyService.FindByDownloadId(trackedDownload.DownloadItem.DownloadId)
                .OrderByDescending(h => h.Date)
                .ToList();

            var grabbedHistory = historyItems.Where(h => h.EventType == GameHistoryEventType.Grabbed).ToList();
            var releaseInfo = grabbedHistory.Count > 0 ? new GrabbedReleaseInfo(grabbedHistory) : null;

            if (allEpisodesImported)
            {
                _logger.Debug("All games were imported for {0}", trackedDownload.DownloadItem.Title);
                trackedDownload.State = TrackedDownloadState.Imported;

                _eventAggregator.PublishEvent(new DownloadCompletedEvent(trackedDownload,
                    trackedDownload.RemoteGame.Series.Id,
                    importResults.Where(c => c.Result == ImportResultType.Imported && c.RomFile != null).Select(c => c.RomFile).ToList(),
                    releaseInfo));

                if (isCollectionDownload && _commandQueueManager != null && trackedDownload.RemoteGame?.Series != null)
                {
                    var platformId = trackedDownload.RemoteGame.Series.Id;
                    var hasRemainingMissing = (_episodeService.GetEpisodeBySeries(platformId) ?? new List<Game>())
                        .Any(e => e.Monitored && !e.HasFile);

                    if (hasRemainingMissing)
                    {
                        _logger.Info("Collection import finished for {0} with remaining missing monitored games; queuing targeted gap-fill search.", trackedDownload.RemoteGame.Series.Title);
                        _commandQueueManager.Push(new PlatformSearchCommand(platformId) { SearchCollectionFirst = false });
                    }
                }

                return true;
            }

            // Double check if all games were imported by checking the history if at least one
            // file was imported. This will allow the decision engine to reject already imported
            // ROM files and still mark the download complete when all files are imported.

            // EDGE CASE: This process relies on GameIds being consistent between executions, if a platform is updated
            // and a game is removed, but later comes back with a different ID then Controllarr will treat it as incomplete.
            // Since imports should be relatively fast and these types of data changes are infrequent this should be quite
            // safe, but commenting for future benefit.

            var atLeastOneEpisodeImported = importResults.Any(c => c.Result == ImportResultType.Imported);
            var allEpisodesImportedInHistory = _trackedDownloadAlreadyImported.IsImported(trackedDownload, historyItems);

            if (allEpisodesImportedInHistory)
            {
                // Log different error messages depending on the circumstances, but treat both as fully imported, because that's the reality.
                // The second message shouldn't be logged in most cases, but continued reporting would indicate an ongoing issue.

                if (atLeastOneEpisodeImported)
                {
                    _logger.Debug("All games were imported in history for {0}", trackedDownload.DownloadItem.Title);
                }
                else
                {
                    _logger.ForDebugEvent()
                           .Message("No games were just imported, but all games were previously imported, possible issue with download history.")
                           .Property("PlatformId", trackedDownload.RemoteGame.Series.Id)
                           .Property("DownloadId", trackedDownload.DownloadItem.DownloadId)
                           .Property("Title", trackedDownload.DownloadItem.Title)
                           .Property("Path", trackedDownload.ImportItem.OutputPath.ToString())
                           .WriteSentryWarn("DownloadHistoryIncomplete")
                           .Log();
                }

                var episodes = _episodeService.GetEpisodes(trackedDownload.RemoteGame.Episodes.Select(e => e.Id));
                var files = _mediaFileService.GetFiles(episodes.Select(e => e.RomFileId).Where(i => i > 0).Distinct());

                trackedDownload.State = TrackedDownloadState.Imported;
                _eventAggregator.PublishEvent(new DownloadCompletedEvent(trackedDownload, trackedDownload.RemoteGame.Series.Id, files, releaseInfo));

                return true;
            }

            _logger.Debug("Not all games have been imported for the release '{0}'", trackedDownload.DownloadItem.Title);
            return false;
        }

        private static readonly HashSet<string> BundledBiosFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "neogeo.zip",
            "neogeo.7z",
            "neocdz.zip",
            "pgm.zip",
            "qsound.zip",
            "qsound_hle.zip",
            "skns.zip",
            "isgsm.zip",
            "decocass.zip",
            "playch10.zip",
            "nss.zip"
        };

        private static bool IsBundledBiosCompanionFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var fileName = Path.GetFileName(path);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            return BundledBiosFileNames.Contains(fileName) ||
                   Regex.IsMatch(fileName, @"(?:^|[\s._\-\(\[])bios(?:$|[\s._\-\)\]])", RegexOptions.IgnoreCase);
        }

        private static bool IsCollectionSkippableRejection(ImportResult result)
        {
            if (IsBundledBiosCompanionFile(result?.ImportDecision?.LocalEpisode?.Path))
            {
                return true;
            }

            var rejections = result?.ImportDecision?.Rejections;
            if (rejections == null || !rejections.Any())
            {
                return false;
            }

            return rejections.All(rej =>
                rej.Reason is ImportRejectionReason.UnverifiedRomHash or
                    ImportRejectionReason.IncompleteDiscSheet or
                    ImportRejectionReason.GameAlreadyImported or
                    ImportRejectionReason.DuplicateLibraryHash or
                    ImportRejectionReason.UnmonitoredDatMatch or
                    ImportRejectionReason.UnsupportedExtension or
                    ImportRejectionReason.PlatformFormatRejected or
                    ImportRejectionReason.NotQualityUpgrade or
                    ImportRejectionReason.NotRevisionUpgrade or
                    ImportRejectionReason.InvalidRegionOrGame or
                    ImportRejectionReason.InvalidFilePath or
                    ImportRejectionReason.UserRejectedExtension or
                    ImportRejectionReason.RegionExtra or
                    ImportRejectionReason.PartialRegion or
                    ImportRejectionReason.ExistingFileHasMoreGames or
                    ImportRejectionReason.Sample or
                    ImportRejectionReason.CrossPlatformMatchImported);
        }

        private static bool IsTransientImportRejection(ImportResult result)
        {
            var rejections = result?.ImportDecision?.Rejections;
            if (rejections == null || !rejections.Any())
            {
                return false;
            }

            return rejections.Any(rej =>
                rej.Reason is ImportRejectionReason.FileLocked or
                    ImportRejectionReason.Unpacking or
                    ImportRejectionReason.MinimumFreeSpace or
                    ImportRejectionReason.Error or
                    ImportRejectionReason.DecisionError);
        }

        private static bool IsAutoFailRejectionReason(ImportRejectionReason? reason)
        {
            return reason is ImportRejectionReason.ArchiveFile or
                ImportRejectionReason.UnverifiedRomHash or
                ImportRejectionReason.IncompleteDiscSheet or
                ImportRejectionReason.PlatformFormatRejected or
                ImportRejectionReason.UnsupportedExtension or
                ImportRejectionReason.DuplicateLibraryHash or
                ImportRejectionReason.CrossPlatformMatchImported;
        }

        private bool ProcessRejectedDownloadClientFiles(TrackedDownload trackedDownload)
        {
            var files = GetDownloadClientFiles(trackedDownload);

            if (files.Empty())
            {
                return false;
            }

            var rejection = _rejectedFileExtensionService.GetRejection(files.Select(f => f.RelativePath));

            if (rejection == null)
            {
                return false;
            }

            _logger.Debug("Download '{0}' has no files to import, but the download client reports a rejected file: {1}", trackedDownload.DownloadItem.Title, rejection.Message);

            var importResult = new ImportResult(new ImportDecision(null, rejection), rejection.Message);

            if (!_rejectedImportService.Process(trackedDownload, importResult))
            {
                return false;
            }

            if (trackedDownload.State != TrackedDownloadState.FailedPending)
            {
                SetStateToImportBlocked(trackedDownload, isDeterministicBlock: true);
            }

            return true;
        }

        private List<DownloadClientFile> GetDownloadClientFiles(TrackedDownload trackedDownload)
        {
            try
            {
                var downloadClient = _downloadClientProvider.Get(trackedDownload.DownloadClient);

                return downloadClient.GetFiles(trackedDownload.DownloadItem).ToList();
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to get files for download '{0}' from download client", trackedDownload.DownloadItem.Title);

                return new List<DownloadClientFile>();
            }
        }

        private void SetStateToImportBlocked(TrackedDownload trackedDownload, bool isDeterministicBlock = false)
        {
            trackedDownload.State = TrackedDownloadState.ImportBlocked;
            trackedDownload.LastImportAttempt = DateTime.UtcNow;
            trackedDownload.IsImportBlockedDeterministic = isDeterministicBlock;
            trackedDownload.BlockedOutputWriteTimeUtc = isDeterministicBlock ? GetOutputLastWriteTimeUtc(trackedDownload) : null;

            if (!trackedDownload.HasNotifiedManualInteractionRequired)
            {
                var reasons = trackedDownload.StatusMessages
                    .SelectMany(m => m.Messages.Any() ? m.Messages : new List<string> { m.Title })
                    .Where(s => s.IsNotNullOrWhiteSpace())
                    .ConcatToString("; ");
                _logger.Warn("Import blocked for '{0}': {1}", trackedDownload.DownloadItem.Title, reasons);

                var grabbedHistories = _historyService.FindByDownloadId(trackedDownload.DownloadItem.DownloadId).Where(h => h.EventType == GameHistoryEventType.Grabbed).ToList();

                trackedDownload.HasNotifiedManualInteractionRequired = true;

                var releaseInfo = grabbedHistories.Count > 0 ? new GrabbedReleaseInfo(grabbedHistories) : null;
                var manualInteractionEvent = new ManualInteractionRequiredEvent(trackedDownload, releaseInfo);

                _eventAggregator.PublishEvent(manualInteractionEvent);
            }
        }

        private DateTime? GetOutputLastWriteTimeUtc(TrackedDownload trackedDownload)
        {
            if (_diskProvider == null || trackedDownload?.ImportItem?.OutputPath == null || trackedDownload.ImportItem.OutputPath.IsEmpty)
            {
                return null;
            }

            try
            {
                var fullPath = trackedDownload.ImportItem.OutputPath.FullPath;
                DateTime writeTime;
                if (_diskProvider.FileExists(fullPath))
                {
                    writeTime = _diskProvider.FileGetLastWrite(fullPath);
                }
                else if (_diskProvider.FolderExists(fullPath))
                {
                    writeTime = _diskProvider.FolderGetLastWrite(fullPath);
                }
                else
                {
                    return null;
                }

                return writeTime == default ? null : writeTime.ToUniversalTime();
            }
            catch (Exception ex)
            {
                _logger.Trace(ex, "Unable to inspect last write time for {0}", trackedDownload.ImportItem.OutputPath);
                return null;
            }
        }

        private void SetImportItem(TrackedDownload trackedDownload)
        {
            trackedDownload.ImportItem = _provideImportItemService.ProvideImportItem(trackedDownload.DownloadItem, trackedDownload.ImportItem);
        }

        private bool ValidatePath(TrackedDownload trackedDownload)
        {
            var downloadItemOutputPath = trackedDownload.ImportItem.OutputPath;

            if (downloadItemOutputPath.IsEmpty)
            {
                trackedDownload.Warn("Download doesn't contain intermediate path, Skipping.");
                return false;
            }

            if ((OsInfo.IsWindows && !downloadItemOutputPath.IsWindowsPath) ||
                (OsInfo.IsNotWindows && !downloadItemOutputPath.IsUnixPath))
            {
                trackedDownload.Warn("[{0}] is not a valid local path. You may need a Remote Path Mapping. Check the download troubleshooting entry on the wiki for details.", downloadItemOutputPath);
                return false;
            }

            return true;
        }
    }
}
