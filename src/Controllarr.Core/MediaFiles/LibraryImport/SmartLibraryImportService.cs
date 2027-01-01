using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Dat;
using Controllarr.Core.Dat.Commands;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.ProgressMessaging;
using Controllarr.Core.RootFolders;
using NLog;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public interface ISmartLibraryImportService
    {
        SmartImportScanResult ScanFolder(string folderPath);
        SmartImportExecuteResult ExecuteImport(SmartImportExecuteRequest request);
        SmartImportJobStatus StartJob(SmartImportStartJobRequest request);
        List<SmartImportJobStatus> GetJobs();
        SmartImportJobStatus GetJob(string jobId);
        SmartImportJobStatus CancelJob(string jobId);
        bool DismissJob(string jobId);
    }

    public class SmartLibraryImportService : ISmartLibraryImportService, IExecute<SmartLibraryImportCommand>
    {
        private const int MaxFinishedJobsRetained = 20;
        private const int MaxCachedScans = 5;
        private static readonly TimeSpan ScanCacheTtl = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan ProgressLogInterval = TimeSpan.FromSeconds(15);

        private static int _activeImportCount;

        public static bool IsImporting => Volatile.Read(ref _activeImportCount) > 0;

        private readonly IDiskProvider _diskProvider;
        private readonly IPlatformService _platformService;
        private readonly IAddPlatformService _addPlatformService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IRomIntakePipeline _romIntakePipeline;
        private readonly Logger _logger;

        private readonly ConcurrentDictionary<string, SmartImportJobRecord> _jobs =
            new ConcurrentDictionary<string, SmartImportJobRecord>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, CachedSmartScan> _scanCache =
            new ConcurrentDictionary<string, CachedSmartScan>(StringComparer.OrdinalIgnoreCase);

        public SmartLibraryImportService(
            IDiskProvider diskProvider,
            IPlatformService platformService,
            IAddPlatformService addPlatformService,
            IRootFolderService rootFolderService,
            IRomIntakePipeline romIntakePipeline,
            Logger logger,
            IManageCommandQueue commandQueueManager = null)
        {
            Ensure.That(romIntakePipeline, () => romIntakePipeline).IsNotNull();

            _diskProvider = diskProvider;
            _platformService = platformService;
            _addPlatformService = addPlatformService;
            _rootFolderService = rootFolderService;
            _romIntakePipeline = romIntakePipeline;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        public SmartImportScanResult ScanFolder(string folderPath)
        {
            return ScanFolderCore(folderPath, jobRecord: null, CancellationToken.None);
        }

        public SmartImportExecuteResult ExecuteImport(SmartImportExecuteRequest request)
        {
            return ExecuteImportCore(request, jobRecord: null, CancellationToken.None);
        }

        public SmartImportJobStatus StartJob(SmartImportStartJobRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FolderPath))
            {
                throw new ArgumentException("FolderPath is required.", nameof(request));
            }

            var normalizedPath = NormalizeFolderPath(request.FolderPath);
            var existingActive = _jobs.Values.FirstOrDefault(j =>
                j.IsActive &&
                j.DryRun == request.DryRun &&
                string.Equals(NormalizeFolderPath(j.FolderPath), normalizedPath, StringComparison.OrdinalIgnoreCase));

            if (existingActive != null)
            {
                return existingActive.ToSnapshot();
            }

            var jobId = Guid.NewGuid().ToString("N");
            var record = new SmartImportJobRecord
            {
                JobId = jobId,
                FolderPath = request.FolderPath.Trim(),
                RootFolderPath = request.RootFolderPath?.Trim() ?? string.Empty,
                Mode = request.Mode,
                AutoAddMissingPlatforms = request.AutoAddMissingPlatforms,
                DryRun = request.DryRun,
                ScanId = request.ScanId?.Trim() ?? string.Empty,
                State = SmartImportJobState.Queued,
                StartedAtUtc = DateTime.UtcNow,
                Message = request.DryRun ? "Queued dry-run preview..." : "Queued scan & import..."
            };

            _jobs[jobId] = record;
            PruneFinishedJobs();

            var command = new SmartLibraryImportCommand
            {
                JobId = jobId,
                FolderPath = record.FolderPath,
                RootFolderPath = record.RootFolderPath,
                Mode = record.Mode,
                AutoAddMissingPlatforms = record.AutoAddMissingPlatforms,
                DryRun = record.DryRun,
                ScanId = record.ScanId,
                FilePaths = request.FilePaths != null
                    ? new List<string>(request.FilePaths)
                    : new List<string>()
            };

            var commandModel = _commandQueueManager?.Push(command, CommandPriority.Normal, CommandTrigger.Manual);
            if (commandModel != null)
            {
                record.SetCommandId(commandModel.Id);
            }

            return record.ToSnapshot();
        }

        public List<SmartImportJobStatus> GetJobs()
        {
            return _jobs.Values
                .Select(j => j.ToSnapshot())
                .OrderByDescending(j => IsActiveState(j.State))
                .ThenByDescending(j => j.StartedAtUtc)
                .ToList();
        }

        public SmartImportJobStatus GetJob(string jobId)
        {
            if (string.IsNullOrWhiteSpace(jobId))
            {
                return null;
            }

            return _jobs.TryGetValue(jobId, out var record) ? record.ToSnapshot() : null;
        }

        public SmartImportJobStatus CancelJob(string jobId)
        {
            if (string.IsNullOrWhiteSpace(jobId) || !_jobs.TryGetValue(jobId, out var record))
            {
                return null;
            }

            if (!record.IsActive)
            {
                return record.ToSnapshot();
            }

            record.RequestCancel();
            if (record.CommandId > 0)
            {
                _commandQueueManager?.Cancel(record.CommandId);
            }

            return record.ToSnapshot();
        }

        public bool DismissJob(string jobId)
        {
            if (string.IsNullOrWhiteSpace(jobId) || !_jobs.TryGetValue(jobId, out var record))
            {
                return false;
            }

            if (record.IsActive)
            {
                return false;
            }

            return _jobs.TryRemove(jobId, out _);
        }

        public void Execute(SmartLibraryImportCommand command)
        {
            if (command == null || string.IsNullOrWhiteSpace(command.FolderPath))
            {
                return;
            }

            var jobId = !string.IsNullOrWhiteSpace(command.JobId)
                ? command.JobId
                : Guid.NewGuid().ToString("N");

            var record = _jobs.GetOrAdd(jobId, id => new SmartImportJobRecord
            {
                JobId = id,
                FolderPath = command.FolderPath,
                RootFolderPath = command.RootFolderPath ?? string.Empty,
                Mode = command.Mode,
                AutoAddMissingPlatforms = command.AutoAddMissingPlatforms,
                DryRun = command.DryRun,
                ScanId = command.ScanId ?? string.Empty,
                State = SmartImportJobState.Queued,
                StartedAtUtc = DateTime.UtcNow
            });

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                ProgressMessageContext.CancellationToken,
                record.CancellationTokenSource.Token);

            try
            {
                if (command.DryRun)
                {
                    record.SetState(SmartImportJobState.Scanning, "Scanning folder with hash index...");
                    _logger.ProgressInfo("Scanning '{0}' for verified ROMs...", command.FolderPath);

                    var scanResult = ScanFolderCore(command.FolderPath, record, linkedCts.Token);
                    record.MarkScanCompleted(scanResult);
                    _logger.ProgressInfo(
                        "Preview complete: {0} verified, {1} duplicate(s), {2} unverified",
                        scanResult.VerifiedCount,
                        scanResult.DuplicateCount,
                        scanResult.UnverifiedCount);
                }
                else
                {
                    var initialState = !string.IsNullOrWhiteSpace(command.ScanId)
                        ? SmartImportJobState.Importing
                        : SmartImportJobState.Scanning;
                    var initialMessage = initialState == SmartImportJobState.Importing
                        ? "Importing cached preview..."
                        : "Scanning and importing verified ROMs...";
                    record.SetState(initialState, initialMessage);
                    _logger.ProgressInfo(initialMessage);

                    var executeResult = ExecuteImportCore(
                        new SmartImportExecuteRequest
                        {
                            FolderPath = command.FolderPath,
                            RootFolderPath = command.RootFolderPath,
                            Mode = command.Mode,
                            AutoAddMissingPlatforms = command.AutoAddMissingPlatforms,
                            ScanId = command.ScanId,
                            FilePaths = command.FilePaths ?? new List<string>()
                        },
                        record,
                        linkedCts.Token);

                    record.MarkExecuteCompleted(executeResult);
                    _logger.ProgressInfo(
                        "Import complete: {0} imported, {1} duplicate(s), {2} unverified, {3} failed",
                        executeResult.ImportedCount,
                        executeResult.SkippedDuplicateCount,
                        executeResult.SkippedUnverifiedCount,
                        executeResult.FailedCount);
                }
            }
            catch (OperationCanceledException)
            {
                record.MarkCancelled();
                _logger.ProgressInfo("Library import cancelled for '{0}'", command.FolderPath);
            }
            catch (Exception ex)
            {
                record.MarkFailed(ex.Message);
                _logger.Error(ex, "Smart library import job failed for '{0}'", command.FolderPath);
            }
            finally
            {
                PruneFinishedJobs();
            }
        }

        private void WaitForActiveDatCatalogUpdate(
            SmartImportJobRecord jobRecord,
            string resumeMessage,
            CancellationToken cancellationToken)
        {
            var loggedWait = false;
            while (IsDatCatalogUpdateActive())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!loggedWait)
                {
                    loggedWait = true;
                    const string waitMessage = "Waiting for DAT catalog databases to finish updating...";
                    jobRecord?.SetState(SmartImportJobState.Queued, waitMessage);
                    _logger?.ProgressInfo(waitMessage);
                }

                if (cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(2)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }

            if (loggedWait)
            {
                jobRecord?.SetState(SmartImportJobState.Scanning, resumeMessage);
                _logger?.ProgressInfo(resumeMessage);
            }
        }

        private bool IsDatCatalogUpdateActive()
        {
            if (DatCatalogUpdateService.IsUpdating)
            {
                return true;
            }

            var commands = _commandQueueManager?.All();
            return commands != null && commands.Any(c =>
                c != null &&
                (c.Status == CommandStatus.Queued || c.Status == CommandStatus.Started) &&
                (c.Body is UpdateDatCatalogsCommand ||
                 string.Equals(c.Name, "UpdateDatCatalogs", StringComparison.OrdinalIgnoreCase)));
        }

        private SmartImportScanResult ScanFolderCore(
            string folderPath,
            SmartImportJobRecord jobRecord,
            CancellationToken cancellationToken)
        {
            WaitForActiveDatCatalogUpdate(jobRecord, "Scanning folder...", cancellationToken);

            var lastProgressLogUtc = DateTime.MinValue;
            var processed = 0;

            var scan = _romIntakePipeline.ScanPathStreaming(
                folderPath,
                new RomIntakeScanOptions
                {
                    InspectArchivesInMemory = true,
                    IncludeBios = true,
                    AllowDiscConversionVerification = true,
                    ExtractArchiveEntriesForCommit = false,
                    RetainCandidates = true,
                    CancellationToken = cancellationToken,
                    OnTotalDiscoveredChanged = total => jobRecord?.SetTotalDiscovered(total),
                    OnCurrentFileChanged = file => jobRecord?.SetCurrentFile(file),
                    OnCandidateProcessed = candidate =>
                    {
                        processed++;
                        if (jobRecord != null)
                        {
                            jobRecord.RecordScanCandidate(candidate);
                            MaybeEmitProgressLog(jobRecord, processed, ref lastProgressLogUtc);
                        }
                    }
                });

            var scanResult = BuildScanResult(folderPath, scan);
            var scanId = CacheScanResult(folderPath, scan, scanResult);
            scanResult.ScanId = scanId;
            return scanResult;
        }

        private SmartImportExecuteResult ExecuteImportCore(
            SmartImportExecuteRequest request,
            SmartImportJobRecord jobRecord,
            CancellationToken cancellationToken)
        {
            var result = new SmartImportExecuteResult();
            if (request == null || string.IsNullOrWhiteSpace(request.FolderPath))
            {
                return result;
            }

            WaitForActiveDatCatalogUpdate(jobRecord, "Scanning and importing verified ROMs...", cancellationToken);

            var selectedSet = request.FilePaths != null && request.FilePaths.Count > 0
                ? new HashSet<string>(request.FilePaths, StringComparer.OrdinalIgnoreCase)
                : null;

            var effectiveRoot = !string.IsNullOrWhiteSpace(request.RootFolderPath)
                ? request.RootFolderPath
                : _rootFolderService?.All()?.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Path))?.Path;

            var platformsBySlug = (_platformService.GetAllSeries() ?? new List<Platform>())
                .Where(p => !string.IsNullOrWhiteSpace(p.TitleSlug))
                .GroupBy(p => p.TitleSlug, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var sharedContext = new RomIntakeContext
            {
                CheckLibraryDuplicates = true,
                AllowBackfillLibraryHash = false,
                AllowDiscConversionVerification = true,
                PlatformsBySlugCache = new Dictionary<string, Platform>(platformsBySlug, StringComparer.OrdinalIgnoreCase)
            };

            var commitMode = request.Mode switch
            {
                SmartImportMode.Copy => RomIntakeCommitMode.Copy,
                SmartImportMode.AdoptInPlace => RomIntakeCommitMode.AdoptInPlace,
                _ => RomIntakeCommitMode.Move
            };

            var affectedPlatformIds = new HashSet<int>();
            var platformsNeedingRefresh = new HashSet<int>();
            var importedCandidatesByArchive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lastProgressLogUtc = DateTime.MinValue;
            var processedCount = 0;

            void ProcessAndCommitCandidate(RomIntakeCandidate candidate)
            {
                processedCount++;
                if (candidate == null)
                {
                    return;
                }

                if (candidate.Status == RomIntakeStatus.HiddenRegion)
                {
                    jobRecord?.SyncCounters(processedCount, result);
                    MaybeEmitProgressLog(jobRecord, processedCount, ref lastProgressLogUtc);
                    return;
                }

                if (candidate.Status == RomIntakeStatus.Duplicate)
                {
                    result.SkippedDuplicateCount++;
                    jobRecord?.SyncCounters(processedCount, result);
                    MaybeEmitProgressLog(jobRecord, processedCount, ref lastProgressLogUtc);
                    return;
                }

                if (candidate.Status is RomIntakeStatus.Unverified or RomIntakeStatus.Corrupt ||
                    string.IsNullOrWhiteSpace(candidate.PlatformSlug))
                {
                    result.SkippedUnverifiedCount++;
                    jobRecord?.SyncCounters(processedCount, result);
                    MaybeEmitProgressLog(jobRecord, processedCount, ref lastProgressLogUtc);
                    return;
                }

                if (selectedSet != null && !selectedSet.Contains(candidate.FilePath))
                {
                    jobRecord?.SyncCounters(processedCount, result);
                    MaybeEmitProgressLog(jobRecord, processedCount, ref lastProgressLogUtc);
                    return;
                }

                jobRecord?.SetState(SmartImportJobState.Importing, null);

                if (!platformsBySlug.TryGetValue(candidate.PlatformSlug, out var targetPlatform))
                {
                    if (!request.AutoAddMissingPlatforms || candidate.PlatformCatalogId <= 0 || string.IsNullOrWhiteSpace(effectiveRoot))
                    {
                        result.FailedCount++;
                        var error = $"Platform '{candidate.PlatformName}' is not in library and could not be auto-provisioned.";
                        if (result.Errors.Count < 200 && !result.Errors.Contains(error, StringComparer.Ordinal))
                        {
                            result.Errors.Add(error);
                        }

                        jobRecord?.SyncCounters(processedCount, result);
                        MaybeEmitProgressLog(jobRecord, processedCount, ref lastProgressLogUtc);
                        return;
                    }

                    targetPlatform = _addPlatformService.AddSeries(new Platform
                    {
                        CatalogId = candidate.PlatformCatalogId,
                        Title = candidate.PlatformName,
                        TitleSlug = candidate.PlatformSlug,
                        RootFolderPath = effectiveRoot,
                        Monitored = true,
                        RegionFolder = true,
                        AddOptions = new AddPlatformOptions { Monitor = MonitorTypes.Skip }
                    });

                    if (targetPlatform == null || string.IsNullOrWhiteSpace(targetPlatform.Path))
                    {
                        result.FailedCount++;
                        var error = $"Failed to provision platform '{candidate.PlatformName}'.";
                        if (result.Errors.Count < 200 && !result.Errors.Contains(error, StringComparer.Ordinal))
                        {
                            result.Errors.Add(error);
                        }

                        jobRecord?.SyncCounters(processedCount, result);
                        MaybeEmitProgressLog(jobRecord, processedCount, ref lastProgressLogUtc);
                        return;
                    }

                    if (targetPlatform.Id > 0)
                    {
                        targetPlatform = _platformService?.GetSeries(targetPlatform.Id) ?? targetPlatform;
                    }

                    platformsBySlug[candidate.PlatformSlug] = targetPlatform;
                    sharedContext.PlatformsBySlugCache[candidate.PlatformSlug] = targetPlatform;
                    if (!string.IsNullOrWhiteSpace(targetPlatform.TitleSlug))
                    {
                        platformsBySlug[targetPlatform.TitleSlug] = targetPlatform;
                        sharedContext.PlatformsBySlugCache[targetPlatform.TitleSlug] = targetPlatform;
                    }

                    result.PlatformsProvisionedCount++;
                    platformsNeedingRefresh.Add(targetPlatform.Id);
                }

                affectedPlatformIds.Add(targetPlatform.Id);

                var commitResult = _romIntakePipeline.CommitLibraryCandidate(
                    candidate,
                    targetPlatform,
                    commitMode,
                    null,
                    sharedContext);

                if (commitResult.Imported)
                {
                    result.ImportedCount++;
                    if (commitResult.NeedsPlatformRefresh)
                    {
                        platformsNeedingRefresh.Add(targetPlatform.Id);
                    }

                    if (!string.IsNullOrWhiteSpace(candidate.SourceArchivePath))
                    {
                        importedCandidatesByArchive[candidate.SourceArchivePath] =
                            importedCandidatesByArchive.GetValueOrDefault(candidate.SourceArchivePath) + 1;
                    }
                }
                else if (commitResult.SkippedDuplicate)
                {
                    result.SkippedDuplicateCount++;
                }
                else if (commitResult.SkippedHiddenRegion)
                {
                    // Intentionally skipped because region is hidden in Collection Settings
                }
                else
                {
                    result.FailedCount++;
                    if (result.Errors.Count < 200 && !string.IsNullOrWhiteSpace(commitResult.Error))
                    {
                        result.Errors.Add($"{candidate.FileName}: {commitResult.Error}");
                    }
                }

                jobRecord?.SyncCounters(processedCount, result);
                MaybeEmitProgressLog(jobRecord, processedCount, ref lastProgressLogUtc);
            }

            Interlocked.Increment(ref _activeImportCount);

            try
            {
                if (TryGetCachedScan(request.ScanId, request.FolderPath, out var cachedScan))
                {
                    ExecuteFromCachedScan(
                        cachedScan,
                        selectedSet,
                        commitMode,
                        result,
                        jobRecord,
                        ProcessAndCommitCandidate,
                        importedCandidatesByArchive,
                        cancellationToken);

                    if (commitMode == RomIntakeCommitMode.Move && !cancellationToken.IsCancellationRequested)
                    {
                        _scanCache.TryRemove(request.ScanId, out _);
                    }
                }
                else
                {
                    _romIntakePipeline.ScanPathStreaming(
                        request.FolderPath,
                        new RomIntakeScanOptions
                        {
                            InspectArchivesInMemory = true,
                            IncludeBios = true,
                            AllowDiscConversionVerification = true,
                            ExtractArchiveEntriesForCommit = true,
                            RetainCandidates = false,
                            CancellationToken = cancellationToken,
                            OnTotalDiscoveredChanged = total => jobRecord?.SetTotalDiscovered(total),
                            OnCurrentFileChanged = file => jobRecord?.SetCurrentFile(file),
                            OnCandidateProcessed = candidate => ProcessAndCommitCandidate(candidate),
                            OnArchiveCompleted = (archivePath, totalEmitted) =>
                            {
                                if (commitMode == RomIntakeCommitMode.Move &&
                                    totalEmitted > 0 &&
                                    !cancellationToken.IsCancellationRequested &&
                                    importedCandidatesByArchive.GetValueOrDefault(archivePath) == totalEmitted &&
                                    _diskProvider.FileExists(archivePath))
                                {
                                    TryDeleteSourceArchive(archivePath);
                                }
                            }
                        },
                        sharedContext);
                }
            }
            finally
            {
                Interlocked.Decrement(ref _activeImportCount);
                result.AffectedPlatformIds = affectedPlatformIds.OrderBy(id => id).ToList();
                jobRecord?.SyncPartialResult(processedCount, result);
                if (platformsNeedingRefresh.Count > 0)
                {
                    _commandQueueManager?.Push(new RefreshPlatformCommand(platformsNeedingRefresh.OrderBy(id => id).ToList(), true));
                }
            }

            return result;
        }

        private void ExecuteFromCachedScan(
            CachedSmartScan cachedScan,
            HashSet<string> selectedSet,
            RomIntakeCommitMode commitMode,
            SmartImportExecuteResult result,
            SmartImportJobRecord jobRecord,
            Action<RomIntakeCandidate> processAndCommitCandidate,
            Dictionary<string, int> importedCandidatesByArchive,
            CancellationToken cancellationToken)
        {
            var allCandidates = cachedScan.IntakeScan.Candidates ?? new List<RomIntakeCandidate>();
            var totalCandidatesByArchive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in allCandidates.Where(c => !string.IsNullOrWhiteSpace(c.SourceArchivePath)))
            {
                totalCandidatesByArchive[c.SourceArchivePath] = totalCandidatesByArchive.GetValueOrDefault(c.SourceArchivePath) + 1;
            }

            result.SkippedDuplicateCount = cachedScan.ScanResult.DuplicateCount;
            result.SkippedUnverifiedCount = cachedScan.ScanResult.UnverifiedCount;

            var eligible = allCandidates
                .Where(c => (c.Status is RomIntakeStatus.Verified or RomIntakeStatus.Bios) &&
                            !string.IsNullOrWhiteSpace(c.PlatformSlug) &&
                            (selectedSet == null || selectedSet.Contains(c.FilePath)))
                .ToList();

            jobRecord?.SetTotalDiscovered(eligible.Count);

            var looseCandidates = eligible.Where(c => string.IsNullOrWhiteSpace(c.SourceArchivePath)).ToList();
            foreach (var candidate in looseCandidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                jobRecord?.SetCurrentFile(candidate.FileName);
                processAndCommitCandidate(candidate);
            }

            var archiveGroups = eligible
                .Where(c => !string.IsNullOrWhiteSpace(c.SourceArchivePath))
                .GroupBy(c => c.SourceArchivePath, StringComparer.OrdinalIgnoreCase);

            foreach (var archiveGroup in archiveGroups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var archivePath = archiveGroup.Key;
                var groupCandidates = archiveGroup.ToList();

                CommitCachedArchiveCandidatesSinglePass(archivePath, groupCandidates, jobRecord, processAndCommitCandidate, cancellationToken);

                if (commitMode == RomIntakeCommitMode.Move &&
                    !cancellationToken.IsCancellationRequested &&
                    totalCandidatesByArchive.TryGetValue(archivePath, out var totalForArchive) &&
                    importedCandidatesByArchive.GetValueOrDefault(archivePath) == totalForArchive &&
                    _diskProvider.FileExists(archivePath))
                {
                    TryDeleteSourceArchive(archivePath);
                }
            }
        }

        private void CommitCachedArchiveCandidatesSinglePass(
            string archivePath,
            List<RomIntakeCandidate> candidates,
            SmartImportJobRecord jobRecord,
            Action<RomIntakeCandidate> processAndCommitCandidate,
            CancellationToken cancellationToken)
        {
            var tempArchiveDir = Path.Combine(Path.GetTempPath(), "ControllarrIntake", Guid.NewGuid().ToString("N"));

            try
            {
                Directory.CreateDirectory(tempArchiveDir);
                var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;
                var archiveName = Path.GetFileName(archivePath);

                var candidatesByEntry = candidates
                    .Where(c => !string.IsNullOrWhiteSpace(c.ArchiveEntryPath))
                    .GroupBy(c => ArchiveRepackService.NormalizeArchiveEntryPath(c.ArchiveEntryPath), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

                var requiredDiscDirs = new HashSet<string>(
                    candidatesByEntry.Keys
                        .Where(k => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(k)))
                        .Select(GetArchiveEntryDirectory),
                    StringComparer.OrdinalIgnoreCase);

                void ExtractAndCommitMatched(string rawKey, Func<Stream> openStream, string preExtractedPath = null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryDir = GetArchiveEntryDirectory(entryKey);
                    var isNeededDirect = candidatesByEntry.TryGetValue(entryKey, out var matchedCandidates);
                    var isNeededCompanion = requiredDiscDirs.Contains(entryDir) &&
                                            DiscSheetHelper.IsCompanionTrackExtension(Path.GetExtension(entryKey));

                    if (!isNeededDirect && !isNeededCompanion)
                    {
                        return;
                    }

                    var targetPath = preExtractedPath;
                    if (string.IsNullOrWhiteSpace(targetPath))
                    {
                        var dirFolder = string.IsNullOrWhiteSpace(entryDir)
                            ? tempArchiveDir
                            : Path.Combine(tempArchiveDir, RomStreamHasher.ComputeStablePositiveInt32(entryDir).ToString());
                        Directory.CreateDirectory(dirFolder);
                        targetPath = Path.Combine(dirFolder, Path.GetFileName(entryKey));
                        using var src = openStream();
                        using var dst = File.Create(targetPath);
                        src.CopyTo(dst);
                    }

                    if (!isNeededDirect || isNeededCompanion)
                    {
                        return;
                    }

                    foreach (var candidate in matchedCandidates)
                    {
                        candidate.PreExtractedFilePath = targetPath;
                        jobRecord?.SetCurrentFile($"{archiveName} / {candidate.FileName}");
                        processAndCommitCandidate(candidate);
                        candidate.PreExtractedFilePath = null;
                    }
                }

                if (ext is ".7z" or ".rar" &&
                    ArchiveRepackService.TryExtractArchiveWithNativeSevenZip(archivePath, tempArchiveDir, cancellationToken))
                {
                    foreach (var extractedFile in Directory.GetFiles(tempArchiveDir, "*", SearchOption.AllDirectories))
                    {
                        var relKey = ArchiveRepackService.NormalizeArchiveEntryPath(Path.GetRelativePath(tempArchiveDir, extractedFile));
                        if (candidatesByEntry.TryGetValue(relKey, out var matched))
                        {
                            foreach (var candidate in matched)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                candidate.PreExtractedFilePath = extractedFile;
                                jobRecord?.SetCurrentFile($"{archiveName} / {candidate.FileName}");
                                processAndCommitCandidate(candidate);
                                candidate.PreExtractedFilePath = null;
                            }
                        }
                    }

                    return;
                }

                if (ext == ".zip")
                {
                    try
                    {
                        using var zip = ZipFile.OpenRead(archivePath);
                        var deferredSheets = new List<(string EntryKey, string TargetPath, List<RomIntakeCandidate> Candidates)>();

                        foreach (var entry in zip.Entries)
                        {
                            if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                            {
                                continue;
                            }

                            var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(entry.FullName);
                            var entryDir = GetArchiveEntryDirectory(entryKey);
                            var isDiscSheet = DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(entryKey));
                            var isNeededDirect = candidatesByEntry.TryGetValue(entryKey, out var matchedCandidates);
                            var isNeededCompanion = requiredDiscDirs.Contains(entryDir) &&
                                                    DiscSheetHelper.IsCompanionTrackExtension(Path.GetExtension(entryKey));

                            if (!isNeededDirect && !isNeededCompanion)
                            {
                                continue;
                            }

                            var dirFolder = string.IsNullOrWhiteSpace(entryDir)
                                ? tempArchiveDir
                                : Path.Combine(tempArchiveDir, RomStreamHasher.ComputeStablePositiveInt32(entryDir).ToString());
                            Directory.CreateDirectory(dirFolder);
                            var targetPath = Path.Combine(dirFolder, Path.GetFileName(entryKey));
                            entry.ExtractToFile(targetPath, true);

                            if (!isNeededDirect)
                            {
                                continue;
                            }

                            if (isDiscSheet)
                            {
                                deferredSheets.Add((entryKey, targetPath, matchedCandidates));
                                continue;
                            }

                            foreach (var candidate in matchedCandidates)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                candidate.PreExtractedFilePath = targetPath;
                                jobRecord?.SetCurrentFile($"{archiveName} / {candidate.FileName}");
                                processAndCommitCandidate(candidate);
                                candidate.PreExtractedFilePath = null;
                            }
                        }

                        foreach (var (_, targetPath, matchedCandidates) in deferredSheets)
                        {
                            foreach (var candidate in matchedCandidates)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                candidate.PreExtractedFilePath = targetPath;
                                jobRecord?.SetCurrentFile($"{archiveName} / {candidate.FileName}");
                                processAndCommitCandidate(candidate);
                                candidate.PreExtractedFilePath = null;
                            }
                        }

                        return;
                    }
                    catch (InvalidDataException)
                    {
                        // Fall through to SharpCompress
                    }
                }

                var sharpDeferredSheets = new List<(string TargetPath, List<RomIntakeCandidate> Candidates)>();
                ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
                {
                    var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryDir = GetArchiveEntryDirectory(entryKey);
                    if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(entryKey)) &&
                        candidatesByEntry.TryGetValue(entryKey, out var sheetCandidates))
                    {
                        var dirFolder = string.IsNullOrWhiteSpace(entryDir)
                            ? tempArchiveDir
                            : Path.Combine(tempArchiveDir, RomStreamHasher.ComputeStablePositiveInt32(entryDir).ToString());
                        Directory.CreateDirectory(dirFolder);
                        var targetPath = Path.Combine(dirFolder, Path.GetFileName(entryKey));
                        using (var src = openStream())
                        using (var dst = File.Create(targetPath))
                        {
                            src.CopyTo(dst);
                        }

                        sharpDeferredSheets.Add((targetPath, sheetCandidates));
                        return;
                    }

                    ExtractAndCommitMatched(rawKey, openStream);
                });

                foreach (var (targetPath, sheetCandidates) in sharpDeferredSheets)
                {
                    foreach (var candidate in sheetCandidates)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        candidate.PreExtractedFilePath = targetPath;
                        jobRecord?.SetCurrentFile($"{archiveName} / {candidate.FileName}");
                        processAndCommitCandidate(candidate);
                        candidate.PreExtractedFilePath = null;
                    }
                }
            }
            finally
            {
                if (Directory.Exists(tempArchiveDir))
                {
                    try
                    {
                        Directory.Delete(tempArchiveDir, true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        _logger.Trace(ex, "Unable to clean up cached archive extraction directory '{0}'", tempArchiveDir);
                    }
                }
            }
        }

        private string CacheScanResult(string folderPath, RomIntakeScanResult intakeScan, SmartImportScanResult scanResult)
        {
            PruneScanCache();

            var scanId = Guid.NewGuid().ToString("N");
            _scanCache[scanId] = new CachedSmartScan
            {
                ScanId = scanId,
                FolderPath = NormalizeFolderPath(folderPath),
                CreatedAtUtc = DateTime.UtcNow,
                IntakeScan = intakeScan,
                ScanResult = scanResult
            };

            PruneScanCache();
            return scanId;
        }

        private bool TryGetCachedScan(string scanId, string folderPath, out CachedSmartScan cachedScan)
        {
            cachedScan = null;
            if (string.IsNullOrWhiteSpace(scanId))
            {
                return false;
            }

            PruneScanCache();
            if (!_scanCache.TryGetValue(scanId, out var entry))
            {
                return false;
            }

            if (DateTime.UtcNow - entry.CreatedAtUtc > ScanCacheTtl)
            {
                _scanCache.TryRemove(scanId, out _);
                return false;
            }

            if (!string.Equals(entry.FolderPath, NormalizeFolderPath(folderPath), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            cachedScan = entry;
            return true;
        }

        private void PruneScanCache()
        {
            var cutoff = DateTime.UtcNow - ScanCacheTtl;
            foreach (var kvp in _scanCache)
            {
                if (kvp.Value.CreatedAtUtc < cutoff)
                {
                    _scanCache.TryRemove(kvp.Key, out _);
                }
            }

            if (_scanCache.Count <= MaxCachedScans)
            {
                return;
            }

            var toRemove = _scanCache.Values
                .OrderBy(s => s.CreatedAtUtc)
                .Take(_scanCache.Count - MaxCachedScans)
                .ToList();
            foreach (var stale in toRemove)
            {
                _scanCache.TryRemove(stale.ScanId, out _);
            }
        }

        private void PruneFinishedJobs()
        {
            var finished = _jobs.Values
                .Where(j => !j.IsActive)
                .OrderByDescending(j => j.CompletedAtUtc ?? j.StartedAtUtc)
                .Skip(MaxFinishedJobsRetained)
                .ToList();

            foreach (var job in finished)
            {
                _jobs.TryRemove(job.JobId, out _);
            }
        }

        private void TryDeleteSourceArchive(string archivePath)
        {
            try
            {
                _diskProvider.DeleteFile(archivePath);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to delete source archive '{0}' after smart import", archivePath);
            }
        }

        private void MaybeEmitProgressLog(SmartImportJobRecord jobRecord, int processedCount, ref DateTime lastProgressLogUtc)
        {
            if (jobRecord == null)
            {
                return;
            }

            var now = DateTime.UtcNow;
            if (now - lastProgressLogUtc < ProgressLogInterval)
            {
                return;
            }

            lastProgressLogUtc = now;
            var snap = jobRecord.ToSnapshot();
            if (snap.DryRun)
            {
                _logger.ProgressInfo(
                    "Scanning {0}/{1} — {2} verified, {3} duplicate(s), {4} unverified",
                    snap.ProcessedCount,
                    snap.TotalDiscoveredFiles,
                    snap.VerifiedCount,
                    snap.SkippedDuplicateCount,
                    snap.SkippedUnverifiedCount);
            }
            else
            {
                _logger.ProgressInfo(
                    "Processing {0}/{1} — {2} imported, {3} duplicate(s), {4} unverified",
                    snap.ProcessedCount,
                    snap.TotalDiscoveredFiles,
                    snap.ImportedCount,
                    snap.SkippedDuplicateCount,
                    snap.SkippedUnverifiedCount);
            }
        }

        private static string NormalizeFolderPath(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                return string.Empty;
            }

            return folderPath.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static string GetArchiveEntryDirectory(string normalizedEntryKey)
        {
            if (string.IsNullOrWhiteSpace(normalizedEntryKey))
            {
                return string.Empty;
            }

            var lastSlash = normalizedEntryKey.LastIndexOf('/');
            return lastSlash > 0 ? normalizedEntryKey.Substring(0, lastSlash) : string.Empty;
        }

        private static bool IsActiveState(SmartImportJobState state)
        {
            return state is SmartImportJobState.Queued or SmartImportJobState.Scanning or SmartImportJobState.Importing;
        }

        private static SmartImportScanResult BuildScanResult(string folderPath, RomIntakeScanResult intakeScan)
        {
            var result = new SmartImportScanResult
            {
                FolderPath = folderPath,
                TotalFilesScanned = intakeScan?.TotalFilesScanned ?? 0
            };

            if (intakeScan?.Candidates == null)
            {
                return result;
            }

            var groupsBySlug = new Dictionary<string, SmartImportPlatformGroup>(StringComparer.OrdinalIgnoreCase);

            foreach (var candidate in intakeScan.Candidates)
            {
                if (candidate.Status == RomIntakeStatus.HiddenRegion)
                {
                    continue;
                }

                if (candidate.Status is RomIntakeStatus.Unverified or RomIntakeStatus.Corrupt ||
                    string.IsNullOrWhiteSpace(candidate.PlatformSlug))
                {
                    result.UnverifiedCount++;
                    result.UnverifiedItems.Add(new SmartImportScanItem
                    {
                        FilePath = candidate.FilePath,
                        FileName = candidate.FileName,
                        Size = candidate.Size,
                        Status = SmartImportItemStatus.Unverified,
                        Crc32 = candidate.Crc32,
                        Sha1 = candidate.Sha1,
                        ChdSha1 = candidate.ChdSha1,
                        Reason = candidate.Reason
                    });
                    continue;
                }

                if (!groupsBySlug.TryGetValue(candidate.PlatformSlug, out var group))
                {
                    group = new SmartImportPlatformGroup
                    {
                        PlatformSlug = candidate.PlatformSlug,
                        PlatformName = candidate.PlatformName,
                        PlatformCatalogId = candidate.PlatformCatalogId,
                        ExistingPlatformId = candidate.ExistingPlatform?.Id
                    };
                    groupsBySlug[candidate.PlatformSlug] = group;
                }

                var isDuplicate = candidate.Status == RomIntakeStatus.Duplicate;
                var scanItem = new SmartImportScanItem
                {
                    FilePath = candidate.FilePath,
                    FileName = candidate.FileName,
                    Size = candidate.Size,
                    Status = isDuplicate ? SmartImportItemStatus.Duplicate : SmartImportItemStatus.Verified,
                    PlatformSlug = candidate.PlatformSlug,
                    PlatformName = candidate.PlatformName,
                    ExistingPlatformId = candidate.ExistingPlatform?.Id,
                    PlatformCatalogId = candidate.PlatformCatalogId,
                    GameName = candidate.GameName,
                    RegionFolder = candidate.RegionFolder,
                    Crc32 = candidate.Crc32,
                    Sha1 = candidate.Sha1,
                    ChdSha1 = candidate.ChdSha1,
                    Reason = candidate.Reason
                };

                group.Items.Add(scanItem);
                if (isDuplicate)
                {
                    group.DuplicateCount++;
                    result.DuplicateCount++;
                }
                else
                {
                    group.VerifiedCount++;
                    group.VerifiedBytes += candidate.Size;
                    result.VerifiedCount++;
                }
            }

            result.Platforms = groupsBySlug.Values
                .OrderByDescending(g => g.VerifiedCount)
                .ThenBy(g => g.PlatformName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return result;
        }

        private sealed class CachedSmartScan
        {
            public string ScanId { get; set; }
            public string FolderPath { get; set; }
            public DateTime CreatedAtUtc { get; set; }
            public RomIntakeScanResult IntakeScan { get; set; }
            public SmartImportScanResult ScanResult { get; set; }
        }

        private sealed class SmartImportJobRecord
        {
            private readonly object _lock = new object();
            private int _commandId;
            private SmartImportJobState _state;
            private DateTime? _completedAtUtc;
            private int _totalDiscoveredFiles;
            private int _processedCount;
            private int _verifiedCount;
            private int _importedCount;
            private int _skippedDuplicateCount;
            private int _skippedUnverifiedCount;
            private int _failedCount;
            private int _platformsProvisionedCount;
            private string _currentFile;
            private string _message;
            private List<int> _affectedPlatformIds = new List<int>();
            private List<string> _errors = new List<string>();
            private SmartImportScanResult _scanResult;
            private SmartImportExecuteResult _executeResult;

            public string JobId { get; set; }
            public string FolderPath { get; set; }
            public string RootFolderPath { get; set; }
            public SmartImportMode Mode { get; set; }
            public bool AutoAddMissingPlatforms { get; set; }
            public bool DryRun { get; set; }
            public string ScanId { get; set; }
            public DateTime StartedAtUtc { get; set; }
            public CancellationTokenSource CancellationTokenSource { get; } = new CancellationTokenSource();

            public int CommandId
            {
                get
                {
                    lock (_lock)
                    {
                        return _commandId;
                    }
                }
            }

            public SmartImportJobState State
            {
                get
                {
                    lock (_lock)
                    {
                        return _state;
                    }
                }
                set
                {
                    lock (_lock)
                    {
                        _state = value;
                    }
                }
            }

            public DateTime? CompletedAtUtc
            {
                get
                {
                    lock (_lock)
                    {
                        return _completedAtUtc;
                    }
                }
            }

            public string Message
            {
                get
                {
                    lock (_lock)
                    {
                        return _message;
                    }
                }
                set
                {
                    lock (_lock)
                    {
                        _message = value;
                    }
                }
            }

            public bool IsActive => IsActiveState(State);

            public void SetCommandId(int commandId)
            {
                lock (_lock)
                {
                    _commandId = commandId;
                }
            }

            public void SetState(SmartImportJobState state, string message)
            {
                lock (_lock)
                {
                    if (!IsActiveState(_state))
                    {
                        return;
                    }

                    _state = state;
                    if (message != null)
                    {
                        _message = message;
                    }
                }
            }

            public void SetTotalDiscovered(int total)
            {
                lock (_lock)
                {
                    _totalDiscoveredFiles = Math.Max(0, total);
                }
            }

            public void SetCurrentFile(string currentFile)
            {
                lock (_lock)
                {
                    _currentFile = currentFile;
                }
            }

            public void RecordScanCandidate(RomIntakeCandidate candidate)
            {
                lock (_lock)
                {
                    _processedCount++;
                    if (candidate?.Status == RomIntakeStatus.HiddenRegion)
                    {
                        return;
                    }

                    if (candidate == null ||
                        candidate.Status is RomIntakeStatus.Unverified or RomIntakeStatus.Corrupt ||
                        string.IsNullOrWhiteSpace(candidate.PlatformSlug))
                    {
                        _skippedUnverifiedCount++;
                    }
                    else if (candidate.Status == RomIntakeStatus.Duplicate)
                    {
                        _skippedDuplicateCount++;
                    }
                    else
                    {
                        _verifiedCount++;
                    }
                }
            }

            public void SyncCounters(int processedCount, SmartImportExecuteResult result)
            {
                lock (_lock)
                {
                    _processedCount = processedCount;
                    _importedCount = result.ImportedCount;
                    _skippedDuplicateCount = result.SkippedDuplicateCount;
                    _skippedUnverifiedCount = result.SkippedUnverifiedCount;
                    _failedCount = result.FailedCount;
                    _platformsProvisionedCount = result.PlatformsProvisionedCount;
                    _errors = result.Errors != null ? new List<string>(result.Errors) : new List<string>();
                }
            }

            public void SyncPartialResult(int processedCount, SmartImportExecuteResult result)
            {
                lock (_lock)
                {
                    _processedCount = processedCount;
                    _importedCount = result.ImportedCount;
                    _skippedDuplicateCount = result.SkippedDuplicateCount;
                    _skippedUnverifiedCount = result.SkippedUnverifiedCount;
                    _failedCount = result.FailedCount;
                    _platformsProvisionedCount = result.PlatformsProvisionedCount;
                    _affectedPlatformIds = result.AffectedPlatformIds != null ? new List<int>(result.AffectedPlatformIds) : new List<int>();
                    _errors = result.Errors != null ? new List<string>(result.Errors) : new List<string>();
                    _executeResult = CloneExecuteResult(result);
                }
            }

            public void RequestCancel()
            {
                lock (_lock)
                {
                    if (!IsActiveState(_state))
                    {
                        return;
                    }

                    _message = "Cancelling...";
                }

                CancellationTokenSource.Cancel();
            }

            public void MarkScanCompleted(SmartImportScanResult scanResult)
            {
                lock (_lock)
                {
                    _state = SmartImportJobState.Completed;
                    _completedAtUtc = DateTime.UtcNow;
                    _scanResult = scanResult;
                    ScanId = scanResult?.ScanId ?? ScanId;
                    _verifiedCount = scanResult?.VerifiedCount ?? _verifiedCount;
                    _skippedDuplicateCount = scanResult?.DuplicateCount ?? _skippedDuplicateCount;
                    _skippedUnverifiedCount = scanResult?.UnverifiedCount ?? _skippedUnverifiedCount;
                    _processedCount = scanResult?.TotalFilesScanned ?? _processedCount;
                    _totalDiscoveredFiles = Math.Max(_totalDiscoveredFiles, _processedCount);
                    _currentFile = null;
                    _message = $"Preview complete: {_verifiedCount} verified, {_skippedDuplicateCount} duplicate(s), {_skippedUnverifiedCount} unverified.";
                }
            }

            public void MarkExecuteCompleted(SmartImportExecuteResult executeResult)
            {
                lock (_lock)
                {
                    _state = SmartImportJobState.Completed;
                    _completedAtUtc = DateTime.UtcNow;
                    _executeResult = CloneExecuteResult(executeResult);
                    _importedCount = executeResult?.ImportedCount ?? _importedCount;
                    _skippedDuplicateCount = executeResult?.SkippedDuplicateCount ?? _skippedDuplicateCount;
                    _skippedUnverifiedCount = executeResult?.SkippedUnverifiedCount ?? _skippedUnverifiedCount;
                    _failedCount = executeResult?.FailedCount ?? _failedCount;
                    _platformsProvisionedCount = executeResult?.PlatformsProvisionedCount ?? _platformsProvisionedCount;
                    _affectedPlatformIds = executeResult?.AffectedPlatformIds != null ? new List<int>(executeResult.AffectedPlatformIds) : new List<int>();
                    _errors = executeResult?.Errors != null ? new List<string>(executeResult.Errors) : new List<string>();
                    _totalDiscoveredFiles = Math.Max(_totalDiscoveredFiles, _processedCount);
                    _currentFile = null;
                    _message = $"Imported {_importedCount} ROM(s). Skipped {_skippedDuplicateCount} duplicate(s) and {_skippedUnverifiedCount} unverified file(s).";
                }
            }

            public void MarkCancelled()
            {
                lock (_lock)
                {
                    _state = SmartImportJobState.Cancelled;
                    _completedAtUtc = DateTime.UtcNow;
                    _currentFile = null;
                    _message = DryRun
                        ? $"Preview cancelled after scanning {_processedCount} file(s)."
                        : $"Import cancelled after importing {_importedCount} ROM(s) ({_skippedDuplicateCount} duplicate(s), {_skippedUnverifiedCount} unverified).";
                }
            }

            public void MarkFailed(string error)
            {
                lock (_lock)
                {
                    _state = SmartImportJobState.Failed;
                    _completedAtUtc = DateTime.UtcNow;
                    _currentFile = null;
                    _message = string.IsNullOrWhiteSpace(error) ? "Library import failed." : error;
                    if (!string.IsNullOrWhiteSpace(error) && !_errors.Contains(error, StringComparer.Ordinal))
                    {
                        _errors.Add(error);
                    }
                }
            }

            public SmartImportJobStatus ToSnapshot()
            {
                lock (_lock)
                {
                    return new SmartImportJobStatus
                    {
                        JobId = JobId,
                        CommandId = _commandId,
                        FolderPath = FolderPath,
                        RootFolderPath = RootFolderPath,
                        Mode = Mode,
                        AutoAddMissingPlatforms = AutoAddMissingPlatforms,
                        DryRun = DryRun,
                        ScanId = ScanId,
                        State = _state,
                        StartedAtUtc = StartedAtUtc,
                        CompletedAtUtc = _completedAtUtc,
                        TotalDiscoveredFiles = _totalDiscoveredFiles,
                        ProcessedCount = _processedCount,
                        VerifiedCount = _verifiedCount,
                        ImportedCount = _importedCount,
                        SkippedDuplicateCount = _skippedDuplicateCount,
                        SkippedUnverifiedCount = _skippedUnverifiedCount,
                        FailedCount = _failedCount,
                        PlatformsProvisionedCount = _platformsProvisionedCount,
                        CurrentFile = _currentFile,
                        Message = _message,
                        AffectedPlatformIds = new List<int>(_affectedPlatformIds),
                        Errors = new List<string>(_errors),
                        ScanResult = _scanResult,
                        ExecuteResult = _executeResult != null ? CloneExecuteResult(_executeResult) : null
                    };
                }
            }

            private static SmartImportExecuteResult CloneExecuteResult(SmartImportExecuteResult source)
            {
                return new SmartImportExecuteResult
                {
                    ImportedCount = source.ImportedCount,
                    SkippedDuplicateCount = source.SkippedDuplicateCount,
                    SkippedUnverifiedCount = source.SkippedUnverifiedCount,
                    FailedCount = source.FailedCount,
                    PlatformsProvisionedCount = source.PlatformsProvisionedCount,
                    AffectedPlatformIds = source.AffectedPlatformIds != null ? new List<int>(source.AffectedPlatformIds) : new List<int>(),
                    Errors = source.Errors != null ? new List<string>(source.Errors) : new List<string>()
                };
            }
        }
    }
}
