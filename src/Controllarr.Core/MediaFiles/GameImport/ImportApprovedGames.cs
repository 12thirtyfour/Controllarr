using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Extras;
using Controllarr.Core.History;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Organizer;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport
{
    public interface IImportApprovedGames
    {
        List<ImportResult> Import(List<ImportDecision> decisions, bool newDownload, DownloadClientItem downloadClientItem = null, ImportMode importMode = ImportMode.Auto);
    }

    public class ImportApprovedGames : IImportApprovedGames
    {
        private readonly IUpgradeMediaFiles _romFileUpgrader;
        private readonly IMediaFileService _mediaFileService;
        private readonly IExtraService _extraService;
        private readonly IExistingExtraFiles _existingExtraFiles;
        private readonly IDiskProvider _diskProvider;
        private readonly IHistoryService _historyService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly Logger _logger;

        public ImportApprovedGames(IUpgradeMediaFiles romFileUpgrader,
                                      IMediaFileService mediaFileService,
                                      IExtraService extraService,
                                      IExistingExtraFiles existingExtraFiles,
                                      IDiskProvider diskProvider,
                                      IHistoryService historyService,
                                      IEventAggregator eventAggregator,
                                      IManageCommandQueue commandQueueManager,
                                      Logger logger,
                                      IBuildFileNames fileNameBuilder = null)
        {
            _romFileUpgrader = romFileUpgrader;
            _mediaFileService = mediaFileService;
            _extraService = extraService;
            _existingExtraFiles = existingExtraFiles;
            _diskProvider = diskProvider;
            _historyService = historyService;
            _eventAggregator = eventAggregator;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
            _fileNameBuilder = fileNameBuilder;
        }

        public List<ImportResult> Import(List<ImportDecision> decisions, bool newDownload, DownloadClientItem downloadClientItem = null, ImportMode importMode = ImportMode.Auto)
        {
            var qualifiedImports = decisions
                .Where(decision => decision.Approved)
                .GroupBy(decision => decision.LocalEpisode.Series.Id)
                .SelectMany(group => group
                    .OrderByDescending(decision => decision.LocalEpisode.Quality, new QualityModelComparer(group.First().LocalEpisode.Series?.QualityProfile?.Value))
                    .ThenByDescending(decision => decision.LocalEpisode.Size))
                .ToList();

            var importResults = new List<ImportResult>();
            var importedHashesByPlatform = new Dictionary<int, HashSet<string>>();
            var existingFilesByPlatform = new Dictionary<int, List<RomFile>>();

            foreach (var importDecision in qualifiedImports.OrderBy(e => e.LocalEpisode.Episodes.Select(game => game.GameNumber).MinOrDefault())
                                                           .ThenByDescending(e => e.LocalEpisode.Size))
            {
                var localGame = importDecision.LocalEpisode;
                var oldFiles = new List<DeletedRomFile>();

                try
                {
                    // check if already imported
                    if (importResults.SelectMany(r => r.ImportDecision.LocalEpisode.Episodes)
                                         .Select(e => e.Id)
                                         .Intersect(localGame.Episodes.Select(e => e.Id))
                                         .Any())
                    {
                        importResults.Add(new ImportResult(importDecision, "Game has already been imported"));
                        continue;
                    }

                    var localHashes = RomHashHelper.ExtractCryptographicHashes(localGame?.RomHashes, localGame?.ReleaseHash, localGame?.ChdHash);
                    if (IsRomFile(localGame.Path))
                    {
                        if (localHashes.Count == 0 && !localGame.RomHashVerified)
                        {
                            _logger.Warn("Skipping import of ROM file with no computed hash: {0}", localGame.Path);
                            importResults.Add(new ImportResult(importDecision, "Cannot import ROM file with no computed hash"));
                            continue;
                        }

                        if (localHashes.Count > 0 && localGame.Series != null)
                        {
                            if (!importedHashesByPlatform.TryGetValue(localGame.Series.Id, out var batchHashes))
                            {
                                batchHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                importedHashesByPlatform[localGame.Series.Id] = batchHashes;
                            }

                            var excludeRelativePath = !newDownload &&
                                                      !string.IsNullOrWhiteSpace(localGame.Series.Path) &&
                                                      !string.IsNullOrWhiteSpace(localGame.Path) &&
                                                      localGame.Series.Path.IsParentPath(localGame.Path)
                                ? localGame.Series.Path.GetRelativePath(localGame.Path)
                                : null;

                            var existingHashes = GetExistingPlatformHashes(localGame.Series.Id, excludeRelativePath, existingFilesByPlatform);
                            if (localHashes.Any(h => batchHashes.Contains(h) || existingHashes.Contains(h)))
                            {
                                var dupMessage = "ROM with matching hash has already been imported";
                                _logger.Debug("Skipping duplicate ROM import for {0}; matching hash already imported", localGame.Path);
                                var decisionForResult = newDownload
                                    ? new ImportDecision(localGame, new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, dupMessage))
                                    : importDecision;
                                importResults.Add(new ImportResult(decisionForResult, dupMessage));
                                continue;
                            }
                        }
                    }

                    var romFile = localGame.ToEpisodeFile();
                    romFile.Quality ??= new QualityModel(localGame.RomHashVerified ? Quality.VerifiedGoodDump : Quality.Unknown);
                    localGame.Quality ??= romFile.Quality;
                    romFile.Size = _diskProvider.GetFileSize(localGame.Path);

                    if (downloadClientItem?.DownloadId.IsNotNullOrWhiteSpace() == true)
                    {
                        var grabHistory = _historyService.FindByDownloadId(downloadClientItem.DownloadId)
                            .OrderByDescending(h => h.Date)
                            .FirstOrDefault(h => h.EventType == GameHistoryEventType.Grabbed);

                        if (Enum.TryParse(grabHistory?.Data.GetValueOrDefault("indexerFlags"), true, out IndexerFlags flags))
                        {
                            romFile.IndexerFlags = flags;
                        }

                        // Prefer the release type from the grabbed history
                        if (Enum.TryParse(grabHistory?.Data.GetValueOrDefault("releaseType"), true, out ReleaseType releaseType) &&
                            releaseType != ReleaseType.Unknown)
                        {
                            romFile.ReleaseType = releaseType;
                        }
                    }

                    bool copyOnly;
                    switch (importMode)
                    {
                        default:
                        case ImportMode.Auto:
                            copyOnly = downloadClientItem is { CanMoveFiles: false };
                            break;
                        case ImportMode.Move:
                            copyOnly = false;
                            break;
                        case ImportMode.Copy:
                            copyOnly = true;
                            break;
                    }

                    var requiresInPlaceOrganization = !newDownload && ShouldOrganizeExistingRomFile(localGame, romFile);
                    var adoptedSamePath = false;

                    if (newDownload || requiresInPlaceOrganization)
                    {
                        if (requiresInPlaceOrganization && localGame.Series != null)
                        {
                            localGame.Series.RegionFolder = true;
                        }

                        if (downloadClientItem is { OutputPath.IsEmpty: false })
                        {
                            var outputDirectory = downloadClientItem.OutputPath.Directory.ToString();

                            if (outputDirectory.IsParentPath(localGame.Path))
                            {
                                romFile.OriginalFilePath = outputDirectory.GetRelativePath(localGame.Path);
                            }
                        }

                        try
                        {
                            oldFiles = _romFileUpgrader.UpgradeEpisodeFile(romFile, localGame, copyOnly).OldFiles;
                        }
                        catch (SameFilenameException)
                        {
                            _logger.Debug("ROM file {0} is already at its target destination path; adopting in place.", localGame.Path);
                            adoptedSamePath = true;

                            if (localGame.Series != null &&
                                !string.IsNullOrWhiteSpace(localGame.Series.Path) &&
                                !string.IsNullOrWhiteSpace(localGame.Path) &&
                                localGame.Series.Path.IsParentPath(localGame.Path))
                            {
                                romFile.RelativePath = localGame.Series.Path.GetRelativePath(localGame.Path);
                            }

                            if (localGame.Series != null && !string.IsNullOrWhiteSpace(romFile.RelativePath))
                            {
                                var previousFiles = _mediaFileService.GetFilesWithRelativePath(localGame.Series.Id, romFile.RelativePath);
                                foreach (var previousFile in previousFiles)
                                {
                                    _mediaFileService.Delete(previousFile, DeleteMediaFileReason.ManualOverride);
                                }
                            }
                        }
                    }
                    else
                    {
                        // Delete existing files from the DB mapped to this path
                        var previousFiles = _mediaFileService.GetFilesWithRelativePath(localGame.Series.Id, romFile.RelativePath);

                        foreach (var previousFile in previousFiles)
                        {
                            _mediaFileService.Delete(previousFile, DeleteMediaFileReason.ManualOverride);
                        }
                    }

                    romFile = _mediaFileService.Add(romFile);
                    if (localHashes.Count > 0 && localGame.Series != null)
                    {
                        if (!importedHashesByPlatform.TryGetValue(localGame.Series.Id, out var batchHashes))
                        {
                            batchHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            importedHashesByPlatform[localGame.Series.Id] = batchHashes;
                        }

                        foreach (var h in localHashes)
                        {
                            batchHashes.Add(h);
                        }
                    }

                    importResults.Add(new ImportResult(importDecision, romFile));

                    if (newDownload && !adoptedSamePath)
                    {
                        if (localGame.ScriptImported)
                        {
                            _existingExtraFiles.ImportExtraFiles(localGame.Series, localGame.PossibleExtraFiles, localGame.FileNameBeforeRename);

                            if (localGame.FileNameBeforeRename != romFile.RelativePath)
                            {
                                _extraService.MoveFilesAfterRename(localGame.Series, romFile);
                            }
                        }

                        if (!localGame.ScriptImported || localGame.ShouldImportExtras)
                        {
                            _extraService.ImportEpisode(localGame, romFile, copyOnly);
                        }
                    }

                    _eventAggregator.PublishEvent(new GameImportedEvent(localGame, romFile, oldFiles, newDownload, downloadClientItem));
                }
                catch (RootFolderNotFoundException e)
                {
                    _logger.Warn(e, "Couldn't import game " + localGame);
                    _eventAggregator.PublishEvent(new GameImportFailedEvent(e, localGame, newDownload, downloadClientItem));

                    importResults.Add(new ImportResult(importDecision, "Failed to import game, Root folder missing."));
                }
                catch (DestinationAlreadyExistsException e)
                {
                    _logger.Warn(e, "Couldn't import game " + localGame);
                    importResults.Add(new ImportResult(importDecision, "Failed to import game, Destination already exists."));

                    _commandQueueManager.Push(new RescanPlatformCommand(localGame.Series.Id));
                }
                catch (RecycleBinException e)
                {
                    _logger.Warn(e, "Couldn't import game " + localGame);
                    _eventAggregator.PublishEvent(new GameImportFailedEvent(e, localGame, newDownload, downloadClientItem));

                    importResults.Add(new ImportResult(importDecision, "Failed to import game, unable to move existing file to the Recycle Bin."));
                }
                catch (Exception e)
                {
                    _logger.Warn(e, "Couldn't import game " + localGame);
                    importResults.Add(new ImportResult(importDecision, "Failed to import game"));
                }
            }

            // Adding all the rejected decisions
            importResults.AddRange(decisions.Where(c => !c.Approved)
                                            .Select(d => new ImportResult(d, d.Rejections.Select(r => r.Message).ToArray())));

            return importResults;
        }

        private bool ShouldOrganizeExistingRomFile(LocalGame localGame, RomFile romFile)
        {
            if (localGame?.Series == null ||
                string.IsNullOrWhiteSpace(localGame.Path) ||
                string.IsNullOrWhiteSpace(romFile?.RelativePath))
            {
                return false;
            }

            var ext = Path.GetExtension(localGame.Path);
            if (string.IsNullOrWhiteSpace(ext) || !MediaFileExtensions.RomExtensions.Contains(ext))
            {
                return false;
            }

            if (!_diskProvider.FileExists(localGame.Path))
            {
                return false;
            }

            var relativeDir = Path.GetDirectoryName(romFile.RelativePath);
            if (string.IsNullOrWhiteSpace(relativeDir))
            {
                return true;
            }

            if (RomFileMovingService.ShouldPostProcessInPlace(localGame.Path, localGame.Series))
            {
                return true;
            }

            var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(localGame.Series);
            if (ArchiveRepackService.IsArchiveExtension(ext) &&
                RomFileMovingService.ShouldUnwrapArchiveBeforeMove(localGame.Path, ext, shouldCompress, localGame.Series))
            {
                return true;
            }

            if (_fileNameBuilder != null && localGame.Episodes != null && localGame.Episodes.Any())
            {
                try
                {
                    localGame.Series.RegionFolder = true;
                    var expectedFilePath = _fileNameBuilder.BuildFilePath(
                        localGame.Episodes,
                        localGame.Series,
                        romFile,
                        ext);

                    if (!string.IsNullOrWhiteSpace(expectedFilePath) && !localGame.Path.PathEquals(expectedFilePath))
                    {
                        var sameDirectory = (Path.GetDirectoryName(localGame.Path) ?? string.Empty)
                            .PathEquals(Path.GetDirectoryName(expectedFilePath) ?? string.Empty);
                        if (sameDirectory && _diskProvider.FileExists(expectedFilePath))
                        {
                            return false;
                        }

                        return true;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Trace(ex, "Unable to check if existing ROM file {0} needs organization", localGame?.Path);
                }
            }

            return false;
        }

        private static bool IsRomFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var ext = Path.GetExtension(path);
            if (string.IsNullOrWhiteSpace(ext))
            {
                return false;
            }

            return MediaFileExtensions.RomExtensions.Contains(ext) || DiscSheetHelper.IsDiscSheetExtension(ext);
        }

        private HashSet<string> GetExistingPlatformHashes(int platformId, string excludeRelativePath, Dictionary<int, List<RomFile>> cache)
        {
            if (_mediaFileService == null || platformId <= 0)
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            if (!cache.TryGetValue(platformId, out var files))
            {
                files = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
                cache[platformId] = files;
            }

            return RomHashHelper.BuildPlatformHashSet(files, excludeRelativePath);
        }
    }
}
