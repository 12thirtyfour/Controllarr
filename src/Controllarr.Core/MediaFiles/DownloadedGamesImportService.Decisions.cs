using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles
{
    public partial class DownloadedGamesImportService
    {
        private List<ImportResult> TryHandleNoWastedDownload(FileInfo fileInfo, Platform targetPlatform, ImportMode importMode, DownloadClientItem downloadClientItem, LocalGame existingLocalGame)
        {
            if (fileInfo == null || !fileInfo.Exists || downloadClientItem == null)
            {
                return null;
            }

            try
            {
                var candidate = _romIntakePipeline.IdentifyFile(
                    fileInfo.FullName,
                    new RomIntakeContext
                    {
                        PreferredPlatform = targetPlatform,
                        PrecomputedHashes = existingLocalGame?.RomHashes,
                        CheckLibraryDuplicates = true,
                        AllowBackfillLibraryHash = true,
                        AllowDiscConversionVerification = false
                    });

                var hashes = candidate.Hashes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                if (candidate.DuplicateLibraryFile != null)
                {
                    var duplicateMessage = $"File '{fileInfo.Name}' failed verification and its hash matches already-imported library file '{candidate.DuplicateLibraryFile.RelativePath ?? candidate.DuplicateLibraryFile.Path}'. Failing and blocklisting download.";
                    _logger.Info(duplicateMessage);

                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = fileInfo.FullName, RomHashes = hashes },
                                new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, duplicateMessage)),
                            duplicateMessage)
                    };
                }

                if (candidate.Status == RomIntakeStatus.HiddenRegion)
                {
                    var hiddenMessage = string.IsNullOrWhiteSpace(candidate.Reason)
                        ? $"File '{fileInfo.Name}' belongs to a hidden region in Collection Settings and will not be imported."
                        : candidate.Reason;
                    _logger.Info("No Wasted Downloads: {0}", hiddenMessage);

                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = fileInfo.FullName, RomHashes = hashes },
                                new ImportRejection(ImportRejectionReason.HiddenRegion, hiddenMessage)),
                            hiddenMessage)
                    };
                }

                if (candidate.DatEntry == null)
                {
                    return null;
                }

                var matchedPlatform = candidate.ExistingPlatform;
                var matchedGame = candidate.MatchedGame;
                var matchedPlatformSlug = candidate.PlatformSlug;

                if (matchedPlatform != null && matchedGame != null && matchedGame.HasFile)
                {
                    var alreadyHaveMessage = $"Matches '{matchedGame.Title}' ({matchedPlatform.Title}), which is already imported in your library; failing and blocklisting download.";
                    _logger.Info("No Wasted Downloads: File '{0}' {1}", fileInfo.Name, alreadyHaveMessage);

                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = fileInfo.FullName },
                                new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, alreadyHaveMessage)),
                            alreadyHaveMessage)
                    };
                }

                if (matchedPlatform != null && matchedGame != null && matchedPlatform.Monitored && matchedGame.Monitored)
                {
                    _logger.Info(
                        "No Wasted Downloads: File '{0}' matched monitored ROM '{1}' on platform '{2}'. Importing for matched ROM and failing original request.",
                        fileInfo.Name,
                        matchedGame.Title,
                        matchedPlatform.Title);

                    bool crossImported;
                    if (!ShouldExtractSingleGameArchiveForImport(fileInfo.FullName, matchedPlatform))
                    {
                        var commitMode = importMode == ImportMode.Copy
                            ? RomIntakeCommitMode.Copy
                            : (importMode == ImportMode.Move
                                ? RomIntakeCommitMode.Move
                                : ((downloadClientItem == null || downloadClientItem.CanMoveFiles)
                                    ? RomIntakeCommitMode.Move
                                    : RomIntakeCommitMode.Copy));
                        var commitResult = _romIntakePipeline.CommitLibraryCandidate(candidate, matchedPlatform, commitMode, downloadClientItem);
                        crossImported = commitResult.Imported;
                    }
                    else
                    {
                        var matchedLocalGame = new LocalGame
                        {
                            Path = fileInfo.FullName,
                            Size = fileInfo.Length,
                            Series = matchedPlatform,
                            Episodes = new List<Game> { matchedGame },
                            RomHashes = hashes,
                            RomHashVerified = true
                        };

                        var importResults = ImportDecisionsWithArchiveExtraction(
                            new List<ImportDecision> { new ImportDecision(matchedLocalGame) },
                            importMode,
                            matchedPlatform,
                            downloadClientItem);
                        crossImported = importResults.Any(r => r.Result == ImportResultType.Imported);
                    }

                    if (crossImported)
                    {
                        CancelPendingDownloadsForImportedGame(matchedGame.Id, downloadClientItem?.DownloadId);

                        var crossMessage = $"Imported as '{matchedGame.Title}' ({matchedPlatform.Title}); failing original request so search continues.";
                        return new List<ImportResult>
                        {
                            new ImportResult(
                                new ImportDecision(
                                    new LocalGame { Path = fileInfo.FullName },
                                    new ImportRejection(ImportRejectionReason.CrossPlatformMatchImported, crossMessage)),
                                crossMessage)
                        };
                    }
                }

                // Issue #12: ONLY hold for manual intervention if it matches a game IN our libraries that is NOT monitored.
                // If the matched platform or game is not in our configured library at all, fail and blocklist it.
                if (matchedPlatform == null || matchedGame == null)
                {
                    var unownedMessage = $"File '{fileInfo.Name}' does not match any game in your configured libraries; failing and blocklisting download.";
                    _logger.Info("No Wasted Downloads: {0}", unownedMessage);

                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = fileInfo.FullName, RomHashes = hashes },
                                new ImportRejection(ImportRejectionReason.UnverifiedRomHash, unownedMessage)),
                            unownedMessage)
                    };
                }

                var matchedLabel = matchedGame.Title ?? candidate.DatEntry.GameName ?? candidate.DatEntry.RomName ?? fileInfo.Name;
                var platformLabel = matchedPlatform.Title ?? candidate.DatFileName ?? candidate.PlatformSlug ?? "Unknown Platform";
                var isSamePlatform = targetPlatform != null &&
                    (matchedPlatform.Id == targetPlatform.Id ||
                     string.Equals(
                         PlatformCompatibilityValidator.NormalizePlatformSlug(targetPlatform.TitleSlug, targetPlatform.Title),
                         matchedPlatformSlug,
                         StringComparison.OrdinalIgnoreCase));

                var holdMessage = isSamePlatform
                    ? $"Held for review (unmonitored ROM): '{matchedLabel}' on '{targetPlatform.Title}' is a valid DAT-verified ROM, but this version is unmonitored in your library. Use Manual Import to keep it, or remove from queue to discard."
                    : $"Held for review (different platform / unmonitored): Downloaded for '{targetPlatform?.Title}', but file is a valid DAT-verified ROM for unmonitored game '{matchedLabel}' ({platformLabel}). Use Manual Import to keep it, or remove from queue to discard.";

                _logger.Warn("No Wasted Downloads: {0}", holdMessage);

                return new List<ImportResult>
                {
                    new ImportResult(
                        new ImportDecision(
                            new LocalGame { Path = fileInfo.FullName },
                            new ImportRejection(ImportRejectionReason.UnmonitoredDatMatch, holdMessage)),
                        holdMessage)
                };
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to cross-match rejected file '{0}' in DAT cache.", fileInfo.FullName);
                return null;
            }
        }

        private void CancelPendingDownloadsForImportedGame(int importedGameId, string currentDownloadId)
        {
            if (_trackedDownloadService == null || importedGameId <= 0)
            {
                return;
            }

            try
            {
                var pending = _trackedDownloadService.GetTrackedDownloads()
                    .Where(t =>
                        t?.DownloadItem != null &&
                        !string.Equals(t.DownloadItem.DownloadId, currentDownloadId, StringComparison.OrdinalIgnoreCase) &&
                        t.State != TrackedDownloadState.Imported &&
                        t.State != TrackedDownloadState.Failed &&
                        t.RemoteGame?.Episodes != null &&
                        t.RemoteGame.Episodes.Count == 1 &&
                        t.RemoteGame.Episodes[0].Id == importedGameId)
                    .ToList();

                foreach (var other in pending)
                {
                    _logger.Info(
                        "Cancelling redundant download '{0}' because game ID {1} was just imported via cross-match.",
                        other.DownloadItem.Title,
                        importedGameId);
                    other.Fail();
                    _trackedDownloadService.StopTracking(other.DownloadItem.DownloadId);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to cancel redundant downloads for imported game ID {0}", importedGameId);
            }
        }

        private List<ImportResult> TryConvertAndVerifyDiscFile(
            FileInfo fileInfo,
            Platform platform,
            ImportMode importMode,
            DownloadClientItem downloadClientItem,
            ParsedGameInfo downloadClientItemInfo)
        {
            if (fileInfo == null || !fileInfo.Exists)
            {
                return null;
            }

            var ext = fileInfo.Extension?.ToLowerInvariant();
            if (ext is not (".rvz" or ".chd"))
            {
                return null;
            }

            try
            {
                using var verifiedDisc = _romIntakePipeline.TryDecompressAndVerifyDisc(fileInfo.FullName, platform);
                if (verifiedDisc == null || !verifiedDisc.Success || string.IsNullOrWhiteSpace(verifiedDisc.PrimaryOutputPath))
                {
                    return null;
                }

                var convertedDecisions = _importDecisionMaker.GetImportDecisions(
                    new List<string> { verifiedDisc.PrimaryOutputPath },
                    platform,
                    downloadClientItem,
                    downloadClientItemInfo,
                    null,
                    true);

                if (convertedDecisions == null || !convertedDecisions.Any(d => d.Approved))
                {
                    return null;
                }

                _logger.Info(
                    "Verified disc download '{0}' after converting from {1} to {2}.",
                    fileInfo.Name,
                    ext,
                    Path.GetExtension(verifiedDisc.PrimaryOutputPath));

                var effectiveMode = importMode == ImportMode.Copy ? ImportMode.Copy : ImportMode.Move;
                var results = _importApprovedGames.Import(convertedDecisions, true, downloadClientItem, effectiveMode);

                if (results != null &&
                    results.Any(r => r.Result == ImportResultType.Imported) &&
                    importMode != ImportMode.Copy &&
                    (downloadClientItem == null || downloadClientItem.CanMoveFiles) &&
                    File.Exists(fileInfo.FullName))
                {
                    try
                    {
                        _diskProvider.DeleteFile(fileInfo.FullName);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to delete converted source disc '{0}' after import", fileInfo.FullName);
                    }
                }

                return results;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to convert and verify disc file '{0}'", fileInfo.FullName);
                return null;
            }
        }

        private void DeleteEmptySubdirectories(string rootPath, HashSet<string> visited = null, int depth = 0)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || depth > 32 || !_diskProvider.FolderExists(rootPath))
            {
                return;
            }

            visited ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!visited.Add(rootPath))
            {
                return;
            }

            try
            {
                foreach (var subDir in _diskProvider.GetDirectories(rootPath))
                {
                    if (string.IsNullOrWhiteSpace(subDir) || visited.Contains(subDir))
                    {
                        continue;
                    }

                    DeleteEmptySubdirectories(subDir, visited, depth + 1);

                    if (!_diskProvider.GetFiles(subDir, false).Any() &&
                        !_diskProvider.GetDirectories(subDir).Any())
                    {
                        _logger.Debug("Deleting empty folder after import: {0}", subDir);
                        _diskProvider.DeleteFolder(subDir, false);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to clean up empty subdirectories in {0}", rootPath);
            }
        }

        private string GetCleanedUpFolderName(string folder)
        {
            folder = folder.Replace("_UNPACK_", "")
                           .Replace("_FAILED_", "");

            return folder;
        }

        private ImportResult FileIsLockedResult(string romFile)
        {
            _logger.Debug("[{0}] is currently locked by another process, skipping", romFile);
            return new ImportResult(new ImportDecision(new LocalGame { Path = romFile }, new ImportRejection(ImportRejectionReason.FileLocked, "Locked file, try again later")), "Locked file, try again later");
        }

        private ImportResult UnknownPlatformResult(string message, string romFile = null)
        {
            var localGame = romFile == null ? null : new LocalGame { Path = romFile };

            return new ImportResult(new ImportDecision(localGame, new ImportRejection(ImportRejectionReason.UnknownPlatform, "Unknown Platform")), message);
        }

        private ImportResult RejectionResult(ImportRejectionReason reason, string message)
        {
            return new ImportResult(new ImportDecision(null, new ImportRejection(reason, message)), message);
        }

        private ImportResult CheckEmptyResultForIssue(string folder)
        {
            var files = _diskProvider.GetFiles(folder, true);
            var rejection = _rejectedFileExtensionService.GetRejection(files);

            if (rejection != null)
            {
                return RejectionResult(rejection.Reason, rejection.Message);
            }

            if (files.Any(file => FileExtensions.ArchiveExtensions.Contains(Path.GetExtension(file))))
            {
                return RejectionResult(ImportRejectionReason.ArchiveFile, "Archive file could not be extracted or contained no valid ROM files");
            }

            return null;
        }

        private void LogInaccessiblePathError(string path)
        {
            if (_runtimeInfo.IsWindowsService)
            {
                var mounts = _diskProvider.GetMounts();
                var mount = mounts.FirstOrDefault(m => m.RootDirectory == Path.GetPathRoot(path));

                if (mount == null)
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. Unable to find a volume mounted for the path. If you're using a mapped network drive see the FAQ for more info", path);
                    return;
                }

                if (mount.DriveType == DriveType.Network)
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. It's recommended to avoid mapped network drives when running as a Windows service. See the FAQ for more info", path);
                    return;
                }
            }

            if (OsInfo.IsWindows)
            {
                if (path.StartsWith(@"\\"))
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. Ensure the user running Controllarr has access to the network share", path);
                    return;
                }
            }

            _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. Ensure the path exists and the user running Controllarr has the correct permissions to access this file/folder", path);
        }
    }
}
