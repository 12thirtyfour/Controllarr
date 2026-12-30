using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.ProgressMessaging;

namespace Controllarr.Core.MediaFiles.GameImport.Manual
{
    public partial class ManualImportService
    {
        public void Execute(ManualImportCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;
            cancellationToken.ThrowIfCancellationRequested();

            _logger.ProgressTrace("Manually importing {0} files using mode {1}", message.Files.Count, message.ImportMode);

            var imported = new List<ImportResult>();
            var importedTrackedDownload = new List<ManuallyImportedFile>();
            var importedUntrackedDownload = new List<ImportResult>();
            var importedZipEntriesByArchive = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var importedSourceDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var manualExtractedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var companionPathsToSkip = DiscSheetHelper.FindCompanionTrackFiles(message.Files.Select(f => f.Path));
            var importedGameIds = new HashSet<int>();
            var importedHashesByPlatform = new Dictionary<int, HashSet<string>>();
            var existingFilesByPlatform = new Dictionary<int, List<RomFile>>();
            var intakeBatchContext = new RomIntakeContext
            {
                CheckLibraryDuplicates = false,
                AllowDiscConversionVerification = false
            };

            for (var i = 0; i < message.Files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _logger.ProgressTrace("Processing file {0} of {1}", i + 1, message.Files.Count);

                var file = message.Files[i];
                if (companionPathsToSkip.Contains(file.Path))
                {
                    _logger.Debug("Skipping companion disc track '{0}' because its primary disc sheet is also queued for import.", file.Path);
                    continue;
                }

                if (!file.Path.Contains(".zip#") && !_diskProvider.FileExists(file.Path) && !File.Exists(file.Path))
                {
                    _logger.Warn("Skipping manual import for '{0}' because the file no longer exists on disk.", file.Path);
                    continue;
                }

                var platform = _platformService.GetSeries(file.PlatformId);
                if (platform != null)
                {
                    platform.RegionFolder = true;
                }

                var games = _gameService.GetEpisodes(file.GameIds);
                var fileGameInfo = Parser.Parser.ParsePath(file.Path) ?? new ParsedGameInfo();
                var existingFile = platform != null && platform.Path.IsParentPath(file.Path);
                var isInLibraryPath = existingFile;
                if (existingFile && platform != null)
                {
                    var relativePath = platform.Path.GetRelativePath(file.Path);
                    var relativeDir = Path.GetDirectoryName(relativePath);
                    var needsRegionFolder = string.IsNullOrWhiteSpace(relativeDir);
                    var needsPostProcess = RomFileMovingService.ShouldPostProcessInPlace(file.Path, platform);

                    if (needsRegionFolder || needsPostProcess || message.ImportMode == ImportMode.Move || message.ImportMode == ImportMode.Auto)
                    {
                        existingFile = false;
                    }
                }

                var actualPath = file.Path;
                string tempExtractDir = null;
                string currentZipPath = null;
                string currentZipEntryName = null;
                List<string> extractedCompanionZipEntries = null;

                if (file.Path.Contains(".zip#"))
                {
                    var parts = file.Path.Split(new[] { ".zip#" }, StringSplitOptions.None);
                    var zipPath = parts[0] + ".zip";
                    var entryName = parts[1];

                    if (File.Exists(zipPath))
                    {
                        currentZipPath = zipPath;
                        currentZipEntryName = entryName;
                        var zipDir = Path.GetDirectoryName(zipPath);
                        if (!string.IsNullOrWhiteSpace(zipDir))
                        {
                            importedSourceDirs.Add(zipDir);
                        }

                        tempExtractDir = Path.Combine(Path.GetTempPath(), "ControllarrImport", Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tempExtractDir);
                        actualPath = Path.Combine(tempExtractDir, Path.GetFileName(entryName));

                        actualPath = ArchiveIntakeExtractor.ExtractSingleArchiveEntry(zipPath, entryName, tempExtractDir, out extractedCompanionZipEntries) ?? actualPath;
                        if (File.Exists(actualPath))
                        {
                            var actualExt = Path.GetExtension(actualPath);
                            if (ArchiveRepackService.IsArchiveExtension(actualExt) &&
                                RomFileMovingService.ShouldUnwrapArchiveBeforeMove(actualPath, actualExt, RomFileMovingService.IsPlatformCompressionEnabled(platform), platform))
                            {
                                try
                                {
                                    var unwrapDir = Path.Combine(tempExtractDir, "nested");
                                    if (ArchiveRepackService.TryUnwrapGameFromArchive(actualPath, unwrapDir, out var unwrappedPath, out _))
                                    {
                                        actualPath = unwrappedPath;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    _logger.Debug(ex, "Failed to extract nested inner ROM archive '{0}'", actualPath);
                                }
                            }
                        }
                    }

                    existingFile = false;
                }
                else
                {
                    var sourceDir = Path.GetDirectoryName(file.Path);
                    if (!string.IsNullOrWhiteSpace(sourceDir) && (platform == null || !platform.Path.IsParentPath(sourceDir)))
                    {
                        importedSourceDirs.Add(sourceDir);
                        for (var cursor = new DirectoryInfo(sourceDir); cursor != null; cursor = cursor.Parent)
                        {
                            if (cursor.Name.EndsWith("_extracted", StringComparison.OrdinalIgnoreCase))
                            {
                                manualExtractedDirs.Add(cursor.FullName);
                                break;
                            }
                        }
                    }
                }

                var isBiosCandidate = (platform != null && _biosService != null && _biosService.IsKnownBiosFileName(Path.GetFileName(actualPath))) ||
                                      RegionHelper.IsBios(Path.GetFileName(actualPath), file.Path, null, actualPath);

                if (isBiosCandidate)
                {
                    var isBios = false;
                    if (_biosService != null && platform != null)
                    {
                        isBios = _biosService.ProcessCandidateBiosFile(actualPath, platform, move: message.ImportMode == ImportMode.Move);
                    }

                    if (!isBios && platform != null && !string.IsNullOrWhiteSpace(platform.Path))
                    {
                        var biosDestDir = Path.Combine(platform.Path, "BIOS");
                        if (!Directory.Exists(biosDestDir))
                        {
                            Directory.CreateDirectory(biosDestDir);
                        }

                        var destFile = Path.Combine(biosDestDir, Path.GetFileName(actualPath));
                        if (message.ImportMode == ImportMode.Move)
                        {
                            File.Move(actualPath, destFile, true);
                        }
                        else
                        {
                            File.Copy(actualPath, destFile, true);
                        }

                        isBios = true;
                    }

                    if (isBios)
                    {
                        var biosDest = platform != null ? Path.Combine(platform.Path, "BIOS", Path.GetFileName(actualPath)) : actualPath;
                        var biosResult = new ImportResult(new ImportDecision(new LocalGame
                        {
                            Path = biosDest,
                            Series = platform
                        }));
                        imported.Add(biosResult);
                        importedUntrackedDownload.Add(biosResult);

                        CleanupTempExtractDir(tempExtractDir);

                        continue;
                    }
                }

                TrackedDownload trackedDownload = null;

                var localGame = new LocalGame
                {
                    ExistingFile = existingFile,
                    Episodes = games,
                    FileEpisodeInfo = fileGameInfo,
                    Path = actualPath,
                    ReleaseGroup = file.ReleaseGroup,
                    Quality = file.Quality,
                    Languages = file.Languages,
                    IndexerFlags = (IndexerFlags)file.IndexerFlags,
                    ReleaseType = file.ReleaseType,
                    Series = platform,
                    Size = 0
                };

                if (file.DownloadId.IsNotNullOrWhiteSpace())
                {
                    trackedDownload = _trackedDownloadService.Find(file.DownloadId);
                    localGame.DownloadClientEpisodeInfo = trackedDownload?.RemoteGame?.ParsedGameInfo;
                    localGame.DownloadItem = trackedDownload?.DownloadItem;
                }

                if (file.FolderName.IsNotNullOrWhiteSpace())
                {
                    localGame.FolderEpisodeInfo = Parser.Parser.ParseTitle(file.FolderName);
                    localGame.SceneSource = !existingFile;
                }

                // Augment game file so imported files have all additional information an automatic import would
                localGame = _aggregationService.Augment(localGame, trackedDownload?.DownloadItem);

                // Apply the user-chosen values.
                localGame.Series = platform;
                localGame.Episodes = games;
                localGame.ReleaseGroup = file.ReleaseGroup;
                localGame.Quality = file.Quality;
                localGame.IndexerFlags = (IndexerFlags)file.IndexerFlags;
                localGame.ReleaseType = file.ReleaseType;

                if (file.Languages is { Count: > 0 } && file.Languages.All(l => l is not null && l.IsValid()))
                {
                    localGame.Languages = file.Languages;
                }

                _romIntakePipeline.EnrichLocalGame(localGame, intakeBatchContext);

                // Reapply user-chosen values after verification so manual overrides are preserved.
                localGame.Series = platform;
                localGame.Episodes = games;
                localGame.ReleaseGroup = file.ReleaseGroup;
                localGame.Quality = file.Quality;
                localGame.IndexerFlags = (IndexerFlags)file.IndexerFlags;
                localGame.ReleaseType = file.ReleaseType;

                if (file.Languages is { Count: > 0 } && file.Languages.All(l => l is not null && l.IsValid()))
                {
                    localGame.Languages = file.Languages;
                }

                if (File.Exists(actualPath) &&
                    (localGame.IsCorruptArchive ||
                     (!RomHashHelper.HasAnyComputedHash(localGame.RomHashes) &&
                      string.IsNullOrWhiteSpace(localGame.ReleaseHash) &&
                      string.IsNullOrWhiteSpace(localGame.ChdHash))))
                {
                    _logger.Warn("Skipping manual import for '{0}' because it is corrupt or has no verifiable ROM hash.", file.Path);
                    CleanupTempExtractDir(tempExtractDir);
                    continue;
                }

                if (localGame.Episodes != null && localGame.Episodes.Any(g => importedGameIds.Contains(g.Id)))
                {
                    _logger.Debug("Skipping duplicate manual import for '{0}' because the game was already imported in this batch.", file.Path);
                    CleanupTempExtractDir(tempExtractDir);
                    continue;
                }

                var localHashes = RomHashHelper.ExtractCryptographicHashes(localGame?.RomHashes, localGame?.ReleaseHash, localGame?.ChdHash);
                var platformKey = platform?.Id ?? 0;
                if (localHashes.Count > 0)
                {
                    if (!importedHashesByPlatform.TryGetValue(platformKey, out var batchHashes))
                    {
                        batchHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        importedHashesByPlatform[platformKey] = batchHashes;
                    }

                    var excludeRelPath = isInLibraryPath && platform != null && !string.IsNullOrWhiteSpace(platform.Path)
                        ? platform.Path.GetRelativePath(file.Path)
                        : null;
                    var existingPlatformHashes = platform != null && platform.Id > 0
                        ? RomHashHelper.BuildPlatformHashSet(GetExistingFilesForPlatform(platform.Id, existingFilesByPlatform), excludeRelPath)
                        : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    if (localHashes.Any(h => batchHashes.Contains(h) || existingPlatformHashes.Contains(h)))
                    {
                        _logger.Debug("Skipping duplicate manual import for '{0}' because a ROM with a matching hash already exists.", file.Path);
                        CleanupTempExtractDir(tempExtractDir);
                        continue;
                    }
                }

                // TODO: Cleanup non-tracked downloads
                var importDecision = new ImportDecision(localGame);

                bool entryImported;
                if (trackedDownload == null)
                {
                    var effectiveImportMode = isInLibraryPath && !existingFile
                        ? ImportMode.Move
                        : message.ImportMode;

                    var importResult = _importApprovedGames.Import(new List<ImportDecision> { importDecision }, !existingFile, null, effectiveImportMode);

                    imported.AddRange(importResult);
                    importedUntrackedDownload.AddRange(importResult);
                    entryImported = importResult.Any(r => r.Result == ImportResultType.Imported);
                }
                else
                {
                    var importResult = _importApprovedGames.Import(new List<ImportDecision> { importDecision }, true, trackedDownload.DownloadItem, message.ImportMode).First();

                    imported.Add(importResult);

                    importedTrackedDownload.Add(new ManuallyImportedFile
                    {
                        TrackedDownload = trackedDownload,
                        ImportResult = importResult
                    });
                    entryImported = importResult.Result == ImportResultType.Imported;
                }

                if (entryImported)
                {
                    if (localGame.Episodes != null)
                    {
                        foreach (var game in localGame.Episodes)
                        {
                            importedGameIds.Add(game.Id);
                        }
                    }

                    if (localHashes.Count > 0)
                    {
                        if (!importedHashesByPlatform.TryGetValue(platformKey, out var batchHashes))
                        {
                            batchHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            importedHashesByPlatform[platformKey] = batchHashes;
                        }

                        foreach (var h in localHashes)
                        {
                            batchHashes.Add(h);
                        }
                    }
                }

                if (entryImported && !string.IsNullOrWhiteSpace(currentZipPath) && !string.IsNullOrWhiteSpace(currentZipEntryName))
                {
                    if (!importedZipEntriesByArchive.TryGetValue(currentZipPath, out var entrySet))
                    {
                        entrySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        importedZipEntriesByArchive[currentZipPath] = entrySet;
                    }

                    entrySet.Add(currentZipEntryName);
                    if (extractedCompanionZipEntries != null)
                    {
                        foreach (var companionEntry in extractedCompanionZipEntries)
                        {
                            entrySet.Add(companionEntry);
                        }
                    }
                }

                CleanupTempExtractDir(tempExtractDir);
            }

            if (imported.Any())
            {
                _logger.ProgressTrace("Manually imported {0} files", imported.Count);

                if (message.ImportMode != ImportMode.Copy &&
                    (_configService == null || _configService.DeleteOriginalAfterConversion))
                {
                    foreach (var pair in importedZipEntriesByArchive)
                    {
                        var zipArchive = pair.Key;
                        if (_diskProvider.FileExists(zipArchive) &&
                            ShouldDeleteSourceZipArchive(zipArchive, pair.Value))
                        {
                            try
                            {
                                _diskProvider.DeleteFile(zipArchive);
                            }
                            catch (Exception ex)
                            {
                                _logger.Debug(ex, "Unable to delete imported source archive '{0}'", zipArchive);
                            }
                        }
                    }
                }

                if (message.ImportMode != ImportMode.Copy &&
                    _configService != null &&
                    _configService.DeleteEmptyFolders)
                {
                    foreach (var sourceDir in importedSourceDirs)
                    {
                        if (_diskProvider.FolderExists(sourceDir) && _diskProvider.GetFiles(sourceDir, true).Empty())
                        {
                            try
                            {
                                _diskProvider.DeleteFolder(sourceDir, true);
                            }
                            catch (Exception ex)
                            {
                                _logger.Debug(ex, "Unable to delete empty source folder '{0}'", sourceDir);
                            }
                        }
                    }
                }
            }

            var untrackedImports = importedUntrackedDownload.Where(i => i.Result == ImportResultType.Imported).ToList();

            if (untrackedImports.Any())
            {
                foreach (var groupedUntrackedImport in untrackedImports.GroupBy(i => new { i.RomFile.PlatformId, i.RomFile.RegionNumber }))
                {
                    var localGames = groupedUntrackedImport.Select(u => u.ImportDecision.LocalEpisode).ToList();
                    var romFiles = groupedUntrackedImport.Select(u => u.RomFile).ToList();
                    var localGame = localGames.First();
                    var platform = localGame.Series;
                    var sourcePath = localGames.Select(l => l.Path).ToList().GetLongestCommonPath();
                    var games = localGames.SelectMany(l => l.Episodes).ToList();
                    var parsedGameInfo = localGame.FolderEpisodeInfo ?? localGame.FileEpisodeInfo;

                    _eventAggregator.PublishEvent(new UntrackedDownloadCompletedEvent(platform, games, romFiles, parsedGameInfo, sourcePath));
                }
            }

            foreach (var groupedTrackedDownload in importedTrackedDownload.GroupBy(i => i.TrackedDownload.DownloadItem.DownloadId).ToList())
            {
                var trackedDownload = groupedTrackedDownload.First().TrackedDownload;
                var importedPlatform = groupedTrackedDownload.FirstOrDefault(g => g.ImportResult?.ImportDecision?.LocalEpisode?.Series != null)?.ImportResult.ImportDecision.LocalEpisode.Series
                    ?? imported.FirstOrDefault(r => r.ImportDecision?.LocalEpisode?.Series != null)?.ImportDecision.LocalEpisode.Series;
                var outputPath = trackedDownload.ImportItem?.OutputPath.FullPath;

                if (!string.IsNullOrWhiteSpace(outputPath) && _diskProvider.FolderExists(outputPath))
                {
                    if (_downloadedGamesImportService.ShouldDeleteFolder(
                            new DirectoryInfo(outputPath), importedPlatform) &&
                        trackedDownload.DownloadItem.CanMoveFiles)
                    {
                        _diskProvider.DeleteFolder(outputPath, true);
                    }
                }
                else if (message.ImportMode != ImportMode.Copy &&
                         trackedDownload.DownloadItem.CanMoveFiles &&
                         !string.IsNullOrWhiteSpace(outputPath))
                {
                    var outputParent = Path.GetDirectoryName(outputPath);
                    var outputStem = Path.GetFileNameWithoutExtension(outputPath);
                    if (!string.IsNullOrWhiteSpace(outputParent) && !string.IsNullOrWhiteSpace(outputStem))
                    {
                        var extractedSibling = Path.Combine(outputParent, outputStem + "_extracted");
                        if (_diskProvider.FolderExists(extractedSibling))
                        {
                            manualExtractedDirs.Add(extractedSibling);
                        }
                    }
                }

                var importedResults = groupedTrackedDownload.Select(c => c.ImportResult)
                    .Where(c => c.Result == ImportResultType.Imported)
                    .ToList();

                if (importedResults.Any())
                {
                    var romFiles = importedResults.Where(i => i.RomFile != null).Select(i => i.RomFile).ToList();
                    var platformId = importedPlatform?.Id ?? trackedDownload.RemoteGame?.Series?.Id ?? 0;

                    trackedDownload.State = TrackedDownloadState.Imported;
                    _eventAggregator.PublishEvent(new DownloadCompletedEvent(
                        trackedDownload,
                        platformId,
                        romFiles,
                        importedResults.First().ImportDecision?.LocalEpisode?.Release));

                    if (trackedDownload.DownloadItem != null &&
                        trackedDownload.DownloadItem.CanBeRemoved &&
                        trackedDownload.DownloadItem.Status != DownloadItemStatus.Downloading)
                    {
                        _trackedDownloadService.StopTracking(trackedDownload.DownloadItem.DownloadId);
                    }
                }
            }

            if (imported.Any(i => i.Result == ImportResultType.Imported) && message.ImportMode != ImportMode.Copy)
            {
                foreach (var extractedDir in manualExtractedDirs)
                {
                    if (_diskProvider.FolderExists(extractedDir))
                    {
                        try
                        {
                            _diskProvider.DeleteFolder(extractedDir, true);
                        }
                        catch (Exception ex)
                        {
                            _logger.Debug(ex, "Unable to delete extracted import folder '{0}'", extractedDir);
                        }
                    }
                }
            }
        }

        private bool ShouldDeleteSourceZipArchive(string zipArchive, HashSet<string> importedEntries)
        {
            if (importedEntries == null || importedEntries.Count == 0)
            {
                return false;
            }

            if (!ArchiveRepackService.IsMultiGameArchive(zipArchive))
            {
                return true;
            }

            try
            {
                using var archive = ZipFile.OpenRead(zipArchive);
                foreach (var entry in archive.Entries)
                {
                    if (ArchiveRepackService.IsJunkEntry(entry.FullName, entry.Name))
                    {
                        continue;
                    }

                    var ext = Path.GetExtension(entry.Name);
                    if (string.IsNullOrWhiteSpace(ext) || !MediaFileExtensions.RomExtensions.Contains(ext))
                    {
                        continue;
                    }

                    if (!importedEntries.Contains(entry.FullName) && !importedEntries.Contains(entry.Name))
                    {
                        _logger.Debug("Preserving multi-game archive '{0}' because entry '{1}' was not imported.", zipArchive, entry.FullName);
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to verify imported entries in '{0}'; preserving archive.", zipArchive);
                return false;
            }
        }

        private void CleanupTempExtractDir(string tempExtractDir)
        {
            if (tempExtractDir != null && Directory.Exists(tempExtractDir))
            {
                try
                {
                    Directory.Delete(tempExtractDir, true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    _logger.Trace(ex, "Unable to clean up manual import temp directory {0}", tempExtractDir);
                }
            }
        }
    }
}
