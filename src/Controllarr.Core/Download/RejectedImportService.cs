using System.Linq;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Indexers;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Messaging.Commands;
using NLog;

namespace Controllarr.Core.Download;

public interface IRejectedImportService
{
    bool Process(TrackedDownload trackedDownload, ImportResult importResult);
}

public class RejectedImportService : IRejectedImportService
{
    private readonly ICachedIndexerSettingsProvider _cachedIndexerSettingsProvider;
    private readonly IManageCommandQueue _commandQueueManager;
    private readonly Logger _logger;

    public RejectedImportService(ICachedIndexerSettingsProvider cachedIndexerSettingsProvider,
                                 Logger logger,
                                 IManageCommandQueue commandQueueManager = null)
    {
        _cachedIndexerSettingsProvider = cachedIndexerSettingsProvider;
        _commandQueueManager = commandQueueManager;
        _logger = logger;
    }

    public bool Process(TrackedDownload trackedDownload, ImportResult importResult)
    {
        if (importResult.Result != ImportResultType.Rejected || importResult.ImportDecision?.Rejections == null)
        {
            return false;
        }

        var reasons = importResult.ImportDecision.Rejections.Select(r => r.Reason).ToList();

        if (reasons.Contains(ImportRejectionReason.UnmonitoredDatMatch))
        {
            trackedDownload.Warn(new TrackedDownloadStatusMessage(trackedDownload.DownloadItem.Title, importResult.Errors));

            var originalEpisodeIds = trackedDownload.RemoteGame?.Episodes?.Select(e => e.Id).Where(id => id > 0).ToList();
            if (_commandQueueManager != null && originalEpisodeIds != null && originalEpisodeIds.Any())
            {
                _logger.Info("Holding unmonitored DAT match '{0}' for manual verification while re-searching original ROM(s).", trackedDownload.DownloadItem.Title);
                _commandQueueManager.Push(new GameSearchCommand(originalEpisodeIds));
            }

            return true;
        }

        if (reasons.Contains(ImportRejectionReason.DuplicateLibraryHash))
        {
            _logger.Info("Download '{0}' failed verification and its hash matches an already-imported library file; failing and blocklisting release to continue searching.", trackedDownload.DownloadItem.Title);
            if (importResult.Errors != null && importResult.Errors.Any())
            {
                trackedDownload.Warn(new TrackedDownloadStatusMessage(trackedDownload.DownloadItem.Title, importResult.Errors));
            }

            trackedDownload.Fail();
            return true;
        }

        var autoFailReason = reasons.FirstOrDefault(r =>
            r is ImportRejectionReason.CrossPlatformMatchImported or
                ImportRejectionReason.ArchiveFile or
                ImportRejectionReason.HiddenRegion or
                ImportRejectionReason.UnverifiedRomHash or
                ImportRejectionReason.IncompleteDiscSheet or
                ImportRejectionReason.PlatformFormatRejected or
                ImportRejectionReason.UnsupportedExtension);

        if (autoFailReason != default)
        {
            _logger.Trace("Download '{0}' rejected ({1}), marking as failed to continue searching for requested ROM", trackedDownload.DownloadItem.Title, autoFailReason);
            if (importResult.Errors != null && importResult.Errors.Any())
            {
                trackedDownload.Warn(new TrackedDownloadStatusMessage(trackedDownload.DownloadItem.Title, importResult.Errors));
            }

            trackedDownload.Fail();
            return true;
        }

        if (trackedDownload.RemoteGame?.Release == null)
        {
            trackedDownload.Warn(new TrackedDownloadStatusMessage(trackedDownload.DownloadItem.Title, importResult.Errors));
            return true;
        }

        var indexerSettings = _cachedIndexerSettingsProvider.GetSettings(trackedDownload.RemoteGame.Release.IndexerId);

        if (indexerSettings == null)
        {
            trackedDownload.Warn(new TrackedDownloadStatusMessage(trackedDownload.DownloadItem.Title, importResult.Errors));
            return true;
        }

        if (reasons.Contains(ImportRejectionReason.DangerousFile) &&
            indexerSettings.FailDownloads.Contains(FailDownloads.PotentiallyDangerous))
        {
            _logger.Trace("Download '{0}' contains potentially dangerous file, marking as failed", trackedDownload.DownloadItem.Title);
            trackedDownload.Fail();
        }
        else if (reasons.Contains(ImportRejectionReason.ExecutableFile) &&
            indexerSettings.FailDownloads.Contains(FailDownloads.Executables))
        {
            _logger.Trace("Download '{0}' contains executable file, marking as failed", trackedDownload.DownloadItem.Title);
            trackedDownload.Fail();
        }
        else if (reasons.Contains(ImportRejectionReason.UserRejectedExtension) &&
                 indexerSettings.FailDownloads.Contains(FailDownloads.UserDefinedExtensions))
        {
            _logger.Trace("Download '{0}' contains user defined rejected file extension, marking as failed", trackedDownload.DownloadItem.Title);
            trackedDownload.Fail();
        }
        else
        {
            trackedDownload.Warn(new TrackedDownloadStatusMessage(trackedDownload.DownloadItem.Title, importResult.Errors));
        }

        return true;
    }
}
