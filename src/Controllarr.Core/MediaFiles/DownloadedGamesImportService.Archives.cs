using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles
{
    public partial class DownloadedGamesImportService
    {
        private List<ImportResult> ImportDecisionsWithArchiveExtraction(
            List<ImportDecision> decisions,
            ImportMode importMode,
            Platform platform,
            DownloadClientItem downloadClientItem)
        {
            if (decisions == null || decisions.Count == 0)
            {
                return _importApprovedGames.Import(decisions, true, downloadClientItem, importMode) ?? new List<ImportResult>();
            }

            var archiveDecisionsToExtract = new List<ImportDecision>();
            var directDecisions = new List<ImportDecision>();

            foreach (var decision in decisions)
            {
                if (decision != null &&
                    decision.Approved &&
                    decision.LocalEpisode != null &&
                    ShouldExtractSingleGameArchiveForImport(decision.LocalEpisode.Path, decision.LocalEpisode.Series ?? platform))
                {
                    archiveDecisionsToExtract.Add(decision);
                }
                else
                {
                    directDecisions.Add(decision);
                }
            }

            if (archiveDecisionsToExtract.Count == 0)
            {
                return _importApprovedGames.Import(decisions, true, downloadClientItem, importMode);
            }

            var allResults = new List<ImportResult>();

            if (directDecisions.Count > 0)
            {
                allResults.AddRange(_importApprovedGames.Import(directDecisions, true, downloadClientItem, importMode));
            }

            var effectiveImportMode = importMode == ImportMode.Auto
                ? ((downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy)
                : importMode;

            foreach (var archiveDecision in archiveDecisionsToExtract)
            {
                allResults.AddRange(ImportExtractedSingleGameArchive(
                    archiveDecision,
                    effectiveImportMode,
                    archiveDecision.LocalEpisode.Series ?? platform,
                    downloadClientItem));
            }

            return allResults;
        }

        private static bool ShouldExtractSingleGameArchiveForImport(string archivePath, Platform platform)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return false;
            }

            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;
            if (!ArchiveRepackService.IsArchiveExtension(ext) ||
                ArchiveRepackService.IsSplitChipRomZip(archivePath, platform?.TitleSlug))
            {
                return false;
            }

            var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(platform);
            return RomFileMovingService.ShouldUnwrapArchiveBeforeMove(archivePath, ext, shouldCompress, platform);
        }

        private List<ImportResult> ImportExtractedSingleGameArchive(
            ImportDecision archiveDecision,
            ImportMode effectiveImportMode,
            Platform targetPlatform,
            DownloadClientItem downloadClientItem)
        {
            var archivePath = archiveDecision.LocalEpisode.Path;
            var baseDir = Path.GetDirectoryName(archivePath);
            var folderPrefix = Path.GetFileNameWithoutExtension(archivePath) + "_extract_" + Guid.NewGuid().ToString("N")[..8];
            var extractDir = !string.IsNullOrWhiteSpace(baseDir)
                ? Path.Combine(baseDir, folderPrefix)
                : Path.Combine(Path.GetTempPath(), folderPrefix);

            try
            {
                _importActivityService?.SetCurrentActivity("Extracting...");
                _logger.Info("Extracting verified single-game archive {0} to {1}", archivePath, extractDir);

                try
                {
                    Directory.CreateDirectory(extractDir);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    _logger.Trace(ex, "Unable to prepare single-game extract directory {0}", extractDir);
                    extractDir = Path.Combine(Path.GetTempPath(), folderPrefix);
                    Directory.CreateDirectory(extractDir);
                }

                var rejectedExtensions = FileExtensions.ParseUserRejectedExtensions(_configService?.UserRejectedExtensions ?? string.Empty);
                var extractedFiles = new List<string>();
                ArchiveIntakeExtractor.ExtractArchiveToDirectory(
                    archivePath,
                    extractDir,
                    volumeFiles: null,
                    rejectedExtensions,
                    recursive: true,
                    maxDepth: 5,
                    deleteNestedSourceArchives: true,
                    collectedFiles: extractedFiles,
                    logger: _logger,
                    filterNonRomJunkFiles: false);

                var biosFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var extractedFile in extractedFiles)
                {
                    var fileName = Path.GetFileName(extractedFile);
                    var isBios = (targetPlatform != null && _biosService != null && _biosService.IsKnownBiosFileName(fileName)) ||
                                 RegionHelper.IsBios(fileName, null, null, extractedFile);
                    if (isBios)
                    {
                        biosFiles.Add(extractedFile);
                        if (_biosService != null && targetPlatform != null)
                        {
                            _biosService.ProcessCandidateBiosFile(extractedFile, targetPlatform, move: effectiveImportMode == ImportMode.Move);
                        }
                    }
                }

                var romCandidates = extractedFiles
                    .Where(f => !biosFiles.Contains(f))
                    .Where(f =>
                    {
                        var ext = Path.GetExtension(f);
                        return MediaFileExtensions.RomExtensions.Contains(ext) ||
                               DiscSheetHelper.IsCompanionTrackExtension(ext);
                    })
                    .ToList();

                var primaryRomPath = ArchiveRepackService.ResolvePrimaryRomFile(romCandidates);
                if (string.IsNullOrWhiteSpace(primaryRomPath) || !File.Exists(primaryRomPath))
                {
                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                archiveDecision.LocalEpisode,
                                new ImportRejection(ImportRejectionReason.ArchiveFile, "Extracted archive did not contain a valid single-game ROM set")),
                            "Extracted archive did not contain a valid single-game ROM set")
                    };
                }

                if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(primaryRomPath)))
                {
                    DiscSheetHelper.RepairSheetInPlaceIfNeeded(primaryRomPath);
                }

                var primaryDir = Path.GetDirectoryName(primaryRomPath);
                if (_configService != null &&
                    _configService.ImportExtraFiles &&
                    !string.IsNullOrWhiteSpace(primaryDir))
                {
                    foreach (var extractedFile in extractedFiles)
                    {
                        if (biosFiles.Contains(extractedFile))
                        {
                            continue;
                        }

                        var ext = Path.GetExtension(extractedFile);
                        if (MediaFileExtensions.RomExtensions.Contains(ext) ||
                            DiscSheetHelper.IsCompanionTrackExtension(ext) ||
                            !File.Exists(extractedFile))
                        {
                            continue;
                        }

                        var fileDir = Path.GetDirectoryName(extractedFile);
                        if (!string.Equals(fileDir, primaryDir, StringComparison.OrdinalIgnoreCase))
                        {
                            var adjacentPath = Path.Combine(primaryDir, Path.GetFileName(extractedFile));
                            if (!File.Exists(adjacentPath))
                            {
                                File.Copy(extractedFile, adjacentPath, overwrite: false);
                            }
                        }
                    }
                }

                var orig = archiveDecision.LocalEpisode;
                var extractedLocalGame = new LocalGame
                {
                    Path = primaryRomPath,
                    Size = DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(primaryRomPath))
                        ? DiscSheetHelper.GetEffectiveFileSize(primaryRomPath)
                        : new FileInfo(primaryRomPath).Length,
                    FileEpisodeInfo = orig.FileEpisodeInfo,
                    DownloadClientEpisodeInfo = orig.DownloadClientEpisodeInfo,
                    DownloadItem = orig.DownloadItem,
                    FolderEpisodeInfo = orig.FolderEpisodeInfo ?? new ParsedGameInfo { ReleaseTitle = Path.GetFileNameWithoutExtension(archivePath) },
                    Series = targetPlatform,
                    Episodes = orig.Episodes,
                    Quality = orig.Quality,
                    Languages = orig.Languages,
                    IndexerFlags = orig.IndexerFlags,
                    ReleaseType = orig.ReleaseType,
                    ExistingFile = false,
                    SceneSource = orig.SceneSource,
                    ReleaseGroup = orig.ReleaseGroup,
                    ReleaseHash = orig.ReleaseHash,
                    SceneName = !string.IsNullOrWhiteSpace(orig.SceneName) ? orig.SceneName : Path.GetFileNameWithoutExtension(primaryRomPath),
                    OtherVideoFiles = false,
                    Release = orig.Release,
                    ShouldImportExtras = orig.ShouldImportExtras,
                    PossibleExtraFiles = orig.PossibleExtraFiles,
                    RomHashVerified = orig.RomHashVerified,
                    RomHashes = orig.RomHashes
                };

                var extractedResults = _importApprovedGames.Import(
                    new List<ImportDecision> { new ImportDecision(extractedLocalGame) },
                    true,
                    downloadClientItem,
                    effectiveImportMode);

                if (effectiveImportMode == ImportMode.Move &&
                    extractedResults.Any(r => r.Result == ImportResultType.Imported) &&
                    !extractedResults.Any(r => r.Result == ImportResultType.Rejected))
                {
                    if (_diskProvider.FileExists(archivePath))
                    {
                        _diskProvider.DeleteFile(archivePath);
                    }
                    else if (File.Exists(archivePath))
                    {
                        File.Delete(archivePath);
                    }
                }

                return extractedResults;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to extract verified single-game archive {0}", archivePath);
                return new List<ImportResult>
                {
                    new ImportResult(
                        new ImportDecision(
                            archiveDecision.LocalEpisode,
                            new ImportRejection(ImportRejectionReason.ArchiveFile, $"Failed to extract archive: {ex.Message}")),
                        $"Failed to extract archive: {ex.Message}")
                };
            }
            finally
            {
                if (Directory.Exists(extractDir))
                {
                    try
                    {
                        Directory.Delete(extractDir, true);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to clean up temporary extraction folder {0}", extractDir);
                    }
                }
            }
        }

        private static bool IsSupportedMultiGameArchiveExtension(string extension)
        {
            return ArchiveRepackService.IsArchiveExtension(extension);
        }

        private bool IsMultiGameZipArchive(string archivePath)
        {
            return ArchiveRepackService.IsMultiGameArchive(archivePath, _biosService);
        }

        private List<ImportResult> ProcessMultiGameZipArchive(FileInfo fileInfo, ImportMode importMode, Platform platform, DownloadClientItem downloadClientItem, int archiveDepth = 0)
        {
            var folderPrefix = Path.GetFileNameWithoutExtension(fileInfo.Name) + "_extract_" + Guid.NewGuid().ToString("N")[..8];
            var extractDir = Path.Combine(fileInfo.DirectoryName ?? Path.GetTempPath(), folderPrefix);
            var effectiveImportMode = importMode == ImportMode.Auto
                ? ((downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy)
                : importMode;
            var preserveExtractDir = false;

            try
            {
                _importActivityService?.SetCurrentActivity("Extracting...");
                _logger.Info("Extracting multi-game archive {0} to {1} for collection import", fileInfo.FullName, extractDir);
                _diskProvider.EnsureFolder(extractDir);

                ArchiveIntakeExtractor.ExtractArchiveToDirectory(
                    fileInfo.FullName,
                    extractDir,
                    volumeFiles: null,
                    rejectedExtensions: null,
                    recursive: false,
                    maxDepth: 0,
                    deleteNestedSourceArchives: false,
                    collectedFiles: null,
                    logger: _logger,
                    filterNonRomJunkFiles: true);

                var parsedArchiveInfo = Parser.Parser.ParseTitle(Path.GetFileNameWithoutExtension(fileInfo.Name));
                var folderResults = ProcessFolder(new DirectoryInfo(extractDir), importMode, platform, downloadClientItem, archiveDepth + 1, parsedArchiveInfo, isTemporaryExtractDir: true);

                if (_diskProvider.FolderExists(extractDir))
                {
                    DeleteEmptySubdirectories(extractDir);
                }

                var isExtractDirEmpty = _diskProvider.FolderExists(extractDir) &&
                                        !_diskProvider.GetFiles(extractDir, true).Any();

                var importedAny = folderResults.Any(i => i.Result == ImportResultType.Imported);
                var hasRemainingUnimportedFiles = folderResults.Any(i => i.Result == ImportResultType.Rejected) ||
                                                  (_diskProvider.FolderExists(extractDir) && !isExtractDirEmpty && !ShouldDeleteFolder(new DirectoryInfo(extractDir), platform));

                if (effectiveImportMode == ImportMode.Move &&
                    ((importedAny && !hasRemainingUnimportedFiles) || isExtractDirEmpty))
                {
                    if (downloadClientItem == null && _diskProvider.FileExists(fileInfo.FullName))
                    {
                        _diskProvider.DeleteFile(fileInfo.FullName);
                    }
                }
                else if (downloadClientItem == null &&
                         effectiveImportMode == ImportMode.Move &&
                         importedAny &&
                         hasRemainingUnimportedFiles)
                {
                    preserveExtractDir = true;
                }

                return folderResults;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to extract multi-game archive {0}", fileInfo.FullName);
                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.ArchiveFile, $"Failed to extract multi-game archive: {ex.Message}")
                };
            }
            finally
            {
                if (!preserveExtractDir && _diskProvider.FolderExists(extractDir))
                {
                    try
                    {
                        _diskProvider.DeleteFolder(extractDir, true);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to clean up multi-game extraction folder {0}", extractDir);
                    }
                }
            }
        }

        private bool ShouldExtractRejectedArchive(ImportDecision decision)
        {
            if (decision == null || decision.Approved)
            {
                return false;
            }

            var decisionPath = decision.LocalEpisode?.Path;
            if (string.IsNullOrWhiteSpace(decisionPath) ||
                !ArchiveIntakeExtractor.IsExtractableArchiveFile(decisionPath) ||
                ArchiveRepackService.IsNonRomArchiveJunkFile(decisionPath) ||
                ArchiveRepackService.IsSplitChipRomZip(decisionPath, decision.LocalEpisode?.Series?.TitleSlug) ||
                !File.Exists(decisionPath))
            {
                return false;
            }

            var reasons = decision.Rejections?.Select(r => r.Reason).ToList() ?? new List<ImportRejectionReason>();
            if (reasons.Any(r => r is ImportRejectionReason.DangerousFile or
                                     ImportRejectionReason.ExecutableFile or
                                     ImportRejectionReason.UserRejectedExtension or
                                     ImportRejectionReason.DuplicateLibraryHash))
            {
                return false;
            }

            var onlyAlreadyImported = reasons.Count > 0 && reasons.All(r => r == ImportRejectionReason.GameAlreadyImported);
            if (onlyAlreadyImported && !ArchiveRepackService.HasNestedArchiveEntries(decisionPath))
            {
                return false;
            }

            if (reasons.Contains(ImportRejectionReason.PlatformFormatRejected) &&
                !ArchiveRepackService.HasNestedArchiveEntries(decisionPath))
            {
                _logger.Debug("Skipping extraction of platform-format-rejected archive '{0}' (no nested archives).", Path.GetFileName(decisionPath));
                return false;
            }

            var isHashEvaluatedRejection =
                reasons.Contains(ImportRejectionReason.UnverifiedRomHash) ||
                reasons.Contains(ImportRejectionReason.InvalidRegionOrGame);

            if (isHashEvaluatedRejection &&
                RomHashHelper.HasAnyComputedHash(decision.LocalEpisode?.RomHashes))
            {
                try
                {
                    var entries = ArchiveIntakeExtractor.ListArchiveEntries(decisionPath);
                    var hasNestedArchive = false;
                    var hasDiscSheetOrConvertibleDisc = false;
                    var hasBios = false;
                    var romEntryCount = 0;

                    foreach (var rawEntry in entries)
                    {
                        var norm = ArchiveRepackService.NormalizeArchiveEntryPath(rawEntry);
                        var name = Path.GetFileName(norm);
                        if (string.IsNullOrWhiteSpace(name) ||
                            ArchiveRepackService.IsJunkEntry(norm, name) ||
                            ArchiveRepackService.IsNonRomArchiveJunkFile(norm))
                        {
                            continue;
                        }

                        if (ArchiveIntakeExtractor.IsExtractableArchiveFile(name))
                        {
                            hasNestedArchive = true;
                            break;
                        }

                        if ((_biosService != null && _biosService.IsKnownBiosFileName(name)) ||
                            RegionHelper.IsBios(name, null, null, norm))
                        {
                            hasBios = true;
                            continue;
                        }

                        var ext = Path.GetExtension(name);
                        if (DiscSheetHelper.IsDiscSheetExtension(ext) ||
                            ext.Equals(".chd", StringComparison.OrdinalIgnoreCase) ||
                            ext.Equals(".rvz", StringComparison.OrdinalIgnoreCase))
                        {
                            hasDiscSheetOrConvertibleDisc = true;
                            break;
                        }

                        if (MediaFileExtensions.RomExtensions.Contains(ext))
                        {
                            romEntryCount++;
                        }
                    }

                    if (!hasNestedArchive && !hasDiscSheetOrConvertibleDisc && !hasBios && romEntryCount == 1)
                    {
                        var reasonLabel = string.Join(", ", reasons.Distinct());
                        _logger.Debug("Skipping full extraction of rejected single-ROM archive '{0}' (stream hash already evaluated; reason: {1}).", Path.GetFileName(decisionPath), reasonLabel);
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Trace(ex, "Unable to pre-inspect rejected archive '{0}'; falling back to extraction.", decisionPath);
                }
            }

            return true;
        }

        private List<string> GetUnhandledArchiveFiles(string folderPath, IEnumerable<string> alreadyHandledFiles, string platformSlug = null)
        {
            var allFiles = (_diskProvider.GetFiles(folderPath, true) ?? Array.Empty<string>()).ToList();
            if (allFiles.Count == 0)
            {
                return new List<string>();
            }

            var handledSet = alreadyHandledFiles != null
                ? new HashSet<string>(alreadyHandledFiles, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var allFileSet = new HashSet<string>(allFiles, StringComparer.OrdinalIgnoreCase);
            var archives = new List<string>();

            foreach (var file in allFiles.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var fileName = Path.GetFileName(file);
                var isStandaloneBiosArchive =
                    (_biosService != null && _biosService.IsKnownBiosFileName(fileName)) ||
                    (RegionHelper.IsBios(fileName) &&
                     !(IsSupportedMultiGameArchiveExtension(Path.GetExtension(file)) && IsMultiGameZipArchive(file)));

                if (string.IsNullOrWhiteSpace(file) ||
                    handledSet.Contains(file) ||
                    isStandaloneBiosArchive ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(file) ||
                    ArchiveRepackService.IsSplitChipRomZip(file, platformSlug) ||
                    !ArchiveIntakeExtractor.IsExtractableArchiveFile(file) ||
                    !File.Exists(file))
                {
                    continue;
                }

                if (ArchiveIntakeExtractor.IsSecondaryMultiPartRar(file, allFileSet))
                {
                    continue;
                }

                archives.Add(file);
            }

            return archives;
        }

        private List<ImportResult> ProcessExtractedArchiveFile(
            FileInfo archiveFile,
            ImportMode importMode,
            Platform platform,
            DownloadClientItem downloadClientItem,
            ParsedGameInfo parentFolderInfo,
            int archiveDepth)
        {
            if (ArchiveRepackService.IsNonRomArchiveJunkFile(archiveFile.FullName))
            {
                _logger.Debug("Skipping non-ROM bonus archive: {0}", archiveFile.FullName);
                return new List<ImportResult>();
            }

            var baseDir = archiveFile.DirectoryName;
            var folderPrefix = Path.GetFileNameWithoutExtension(archiveFile.Name) + "_extract_" + Guid.NewGuid().ToString("N")[..8];
            var extractDir = !string.IsNullOrWhiteSpace(baseDir)
                ? Path.Combine(baseDir, folderPrefix)
                : Path.Combine(Path.GetTempPath(), folderPrefix);

            var effectiveImportMode = importMode == ImportMode.Auto
                ? ((downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy)
                : importMode;

            try
            {
                _importActivityService?.SetCurrentActivity("Extracting...");
                _logger.Info("Extracting archive {0} to {1} for automatic import verification", archiveFile.FullName, extractDir);

                try
                {
                    Directory.CreateDirectory(extractDir);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    _logger.Trace(ex, "Unable to prepare archive extract directory {0}", extractDir);
                    extractDir = Path.Combine(Path.GetTempPath(), folderPrefix);
                    Directory.CreateDirectory(extractDir);
                }

                var volumeFiles = ArchiveIntakeExtractor.GetArchiveVolumeFiles(archiveFile);
                ArchiveIntakeExtractor.ExtractArchiveToDirectory(archiveFile.FullName, extractDir, volumeFiles, logger: _logger);

                var parsedArchiveInfo = parentFolderInfo ?? Parser.Parser.ParseTitle(Path.GetFileNameWithoutExtension(archiveFile.Name));
                var folderResults = ProcessFolder(new DirectoryInfo(extractDir), effectiveImportMode, platform, downloadClientItem, archiveDepth + 1, parsedArchiveInfo, isTemporaryExtractDir: true);

                if (folderResults == null || folderResults.Count == 0)
                {
                    var emptyMessage = $"Extracted archive '{archiveFile.Name}' did not contain any valid importable ROM files";
                    _logger.Warn(emptyMessage);
                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = archiveFile.FullName },
                                new ImportRejection(ImportRejectionReason.ArchiveFile, emptyMessage)),
                            emptyMessage)
                    };
                }

                if (effectiveImportMode == ImportMode.Move &&
                    folderResults.Any(r => r.Result == ImportResultType.Imported) &&
                    !folderResults.Any(r => r.Result == ImportResultType.Rejected))
                {
                    foreach (var volume in volumeFiles)
                    {
                        try
                        {
                            if (_diskProvider.FileExists(volume.FullName))
                            {
                                _diskProvider.DeleteFile(volume.FullName);
                            }
                            else if (File.Exists(volume.FullName))
                            {
                                File.Delete(volume.FullName);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.Debug(ex, "Unable to delete source archive volume {0} after successful import", volume.FullName);
                        }
                    }
                }

                return folderResults;
            }
            catch (Exception ex)
            {
                var errorMessage = $"Failed to extract archive '{archiveFile.Name}': {ex.Message}";
                _logger.Warn(ex, "Failed to extract archive {0}", archiveFile.FullName);
                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.ArchiveFile, errorMessage)
                };
            }
            finally
            {
                if (Directory.Exists(extractDir))
                {
                    try
                    {
                        Directory.Delete(extractDir, true);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to clean up temporary extraction folder {0}", extractDir);
                    }
                }
            }
        }
    }
}
