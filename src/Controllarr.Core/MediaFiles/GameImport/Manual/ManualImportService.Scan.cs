using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Games;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.MediaFiles.GameImport.Manual
{
    public partial class ManualImportService
    {
        private List<ManualImportItem> ProcessFolder(string rootFolder, string baseFolder, string downloadId, int? platformId, bool filterExistingFiles)
        {
            DownloadClientItem downloadClientItem = null;
            Platform platform = null;

            var directoryInfo = new DirectoryInfo(baseFolder);

            if (platformId.HasValue)
            {
                platform = _platformService.GetSeries(platformId.Value);
            }
            else
            {
                try
                {
                    platform = _parsingService.GetSeries(directoryInfo.Name);
                }
                catch (MultipleSeriesFoundException e)
                {
                    _logger.Warn(e, "Unable to find platform from title");
                }
            }

            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);
                downloadClientItem = trackedDownload.DownloadItem;

                if (platform == null)
                {
                    platform = trackedDownload.RemoteGame?.Series;
                }
            }

            if (platform == null)
            {
                var files = _diskScanService.FilterPaths(rootFolder, _diskScanService.GetVideoFiles(baseFolder, false));

                if (files.Count > 100)
                {
                    _logger.Warn("Unable to determine platform from folder name and found more than 100 files. Skipping parsing");
                    return ProcessDownloadDirectory(rootFolder, files);
                }

                var subfolders = _diskScanService.FilterPaths(rootFolder, _diskProvider.GetDirectories(baseFolder));

                var processedFiles = files.Select(file => ProcessFile(rootFolder, baseFolder, file, downloadId));
                var processedFolders = subfolders.SelectMany(subfolder => ProcessFolder(rootFolder, subfolder, downloadId, null, filterExistingFiles));

                return processedFiles.Concat(processedFolders).Where(i => i != null).ToList();
            }

            var downloadClientItemInfo = downloadClientItem == null ? null : Parser.Parser.ParseTitle(downloadClientItem.Title);
            var folderInfo = Parser.Parser.ParseTitle(directoryInfo.Name);
            var platformFiles = _diskScanService.FilterPaths(rootFolder, _diskScanService.GetVideoFiles(baseFolder).ToList());
            var decisions = _importDecisionMaker.GetImportDecisions(platformFiles, platform, downloadClientItem, downloadClientItemInfo, folderInfo, SceneSource(platform, baseFolder), filterExistingFiles);

            return decisions.Select(decision => MapItem(decision, rootFolder, downloadId, directoryInfo.Name)).ToList();
        }

        private ManualImportItem ProcessFile(string rootFolder, string baseFolder, string file, string downloadId, Platform platform = null)
        {
            try
            {
                var trackedDownload = GetTrackedDownload(downloadId);
                var relativeFile = baseFolder.GetRelativePath(file);

                if (platform == null)
                {
                    platform = _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);
                }

                if (platform == null)
                {
                    platform = _parsingService.GetSeries(relativeFile);
                }

                if (trackedDownload != null && platform == null)
                {
                    platform = trackedDownload?.RemoteGame?.Series;
                }

                if (platform == null)
                {
                    var relativeParseInfo = Parser.Parser.ParsePath(relativeFile);

                    if (relativeParseInfo != null)
                    {
                        platform = _platformService.FindByTitle(relativeParseInfo.SeriesTitle);
                    }
                }

                if (platform == null)
                {
                    var ext = Path.GetExtension(file);
                    var platformSlug = PlatformCompatibilityValidator.GetPlatformByExtension(ext);
                    if (!string.IsNullOrWhiteSpace(platformSlug))
                    {
                        platform = _platformService.GetAllSeries().FirstOrDefault(p =>
                            string.Equals(PlatformCompatibilityValidator.NormalizePlatformSlug(p.CleanTitle, p.Title), platformSlug, StringComparison.OrdinalIgnoreCase));
                    }
                }

                if (platform == null)
                {
                    var localGame = new LocalGame();
                    localGame.Path = file;
                    localGame.ReleaseGroup = Parser.ReleaseGroupParser.ParseReleaseGroup(file);
                    localGame.Quality = QualityParser.ParseQuality(file);
                    localGame.Languages = LanguageParser.ParseLanguages(file);
                    localGame.Size = _diskProvider.GetFileSize(file);

                    return MapItem(new ImportDecision(localGame,
                        new ImportRejection(ImportRejectionReason.UnknownPlatform, "Unknown Platform")),
                        rootFolder,
                        downloadId,
                        null);
                }

                var downloadClientItemInfo = trackedDownload?.DownloadItem == null ? null : Parser.Parser.ParseTitle(trackedDownload.DownloadItem.Title);

                var importDecisions = _importDecisionMaker.GetImportDecisions(new List<string> { file },
                    platform,
                    trackedDownload?.DownloadItem,
                    downloadClientItemInfo,
                    null,
                    SceneSource(platform, baseFolder));

                if (importDecisions.Any())
                {
                    return MapItem(importDecisions.First(), rootFolder, downloadId, null);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to process file: {0}", file);
            }

            var fallbackItem = new ManualImportItem
            {
                DownloadId = downloadId,
                Path = file,
                RelativePath = rootFolder.GetRelativePath(file),
                Name = Path.GetFileNameWithoutExtension(file),
                Size = _diskProvider.GetFileSize(file),
                Rejections = new List<ImportRejection>()
            };
            EnrichManualImportItem(fallbackItem);
            return fallbackItem;
        }

        private List<ManualImportItem> ProcessDownloadDirectory(string rootFolder, List<string> romFiles)
        {
            var items = new List<ManualImportItem>();

            foreach (var file in romFiles)
            {
                var localGame = new LocalGame();
                localGame.Path = file;
                localGame.Quality = new QualityModel(Quality.Unknown);
                localGame.Languages = new List<Language> { Language.Unknown };
                localGame.Size = _diskProvider.GetFileSize(file);

                items.Add(MapItem(new ImportDecision(localGame), rootFolder, null, null));
            }

            return items;
        }

        private bool SceneSource(Platform platform, string folder)
        {
            return !(platform.Path.PathEquals(folder) || platform.Path.IsParentPath(folder));
        }

        private TrackedDownload GetTrackedDownload(string downloadId)
        {
            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);

                return trackedDownload;
            }

            return null;
        }

        private List<ManualImportItem> EnrichAndFilterScannedItems(List<ManualImportItem> scannedItems, int? platformId, string downloadId, bool filterExistingFiles)
        {
            if (platformId.HasValue)
            {
                var targetPlatform = _platformService.GetSeries(platformId.Value);
                foreach (var item in scannedItems)
                {
                    if (item.Series == null &&
                        PlatformCompatibilityValidator.IsLocalFileCompatible(item.Path, targetPlatform.TitleSlug, targetPlatform.Title))
                    {
                        item.Series = targetPlatform;
                        _unmanagedDiskScanner.EnrichItem(item);
                    }
                }

                scannedItems = scannedItems.Where(i => i.Series?.Id == platformId.Value).ToList();
            }

            if (downloadId.IsNotNullOrWhiteSpace())
            {
                scannedItems.ForEach(i => i.DownloadId = downloadId);
            }

            var existingByPlatform = new Dictionary<int, List<RomFile>>();
            var seenHashesByPlatform = new Dictionary<int, HashSet<string>>();
            var filteredItems = new List<ManualImportItem>();

            foreach (var item in scannedItems)
            {
                if (item == null)
                {
                    continue;
                }

                var isBios = item.RegionNumber == 99 ||
                             (!string.IsNullOrWhiteSpace(item.Path) && RegionHelper.IsBios(Path.GetFileName(item.Path), null, null, item.Path));
                if (isBios)
                {
                    filteredItems.Add(item);
                    continue;
                }

                if (filterExistingFiles &&
                    item.Series != null &&
                    !string.IsNullOrWhiteSpace(item.Series.Path) &&
                    !string.IsNullOrWhiteSpace(item.Path))
                {
                    var existingFiles = GetExistingFilesForPlatform(item.Series.Id, existingByPlatform);
                    if (existingFiles.Any(f => !string.IsNullOrWhiteSpace(f.RelativePath) &&
                                               Path.Combine(item.Series.Path, f.RelativePath).PathEquals(item.Path)))
                    {
                        continue;
                    }
                }

                var itemHashes = RomHashHelper.ExtractCryptographicHashes(item.Hashes);
                if (itemHashes.Count == 0)
                {
                    item.Rejections = AppendRejection(
                        item.Rejections,
                        new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "File has no verifiable ROM hash"));
                    filteredItems.Add(item);
                    continue;
                }

                var itemPlatformId = item.Series?.Id ?? 0;
                if (itemPlatformId > 0)
                {
                    var existingFiles = GetExistingFilesForPlatform(itemPlatformId, existingByPlatform);
                    var excludeRelativePath = item.Series != null && !string.IsNullOrWhiteSpace(item.Series.Path) && item.Series.Path.IsParentPath(item.Path)
                        ? item.Series.Path.GetRelativePath(item.Path)
                        : null;

                    var existingHashes = RomHashHelper.BuildPlatformHashSet(existingFiles, excludeRelativePath);
                    if (itemHashes.Any(h => existingHashes.Contains(h)))
                    {
                        if (filterExistingFiles)
                        {
                            continue;
                        }

                        item.Rejections = AppendRejection(
                            item.Rejections,
                            new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "ROM hash already exists in library"));
                        filteredItems.Add(item);
                        continue;
                    }
                }

                if (!seenHashesByPlatform.TryGetValue(itemPlatformId, out var seenHashes))
                {
                    seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    seenHashesByPlatform[itemPlatformId] = seenHashes;
                }

                if (itemHashes.Any(h => seenHashes.Contains(h)))
                {
                    if (filterExistingFiles)
                    {
                        continue;
                    }

                    item.Rejections = AppendRejection(
                        item.Rejections,
                        new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "Duplicate ROM hash in import batch"));
                    filteredItems.Add(item);
                    continue;
                }

                foreach (var h in itemHashes)
                {
                    seenHashes.Add(h);
                }

                filteredItems.Add(item);
            }

            return filteredItems;
        }

        private ManualImportItem MapItem(ImportDecision decision, string rootFolder, string downloadId, string folderName)
        {
            var item = new ManualImportItem();

            item.Path = decision.LocalEpisode.Path;
            item.FolderName = folderName;
            item.RelativePath = rootFolder.GetRelativePath(decision.LocalEpisode.Path);
            item.Name = Path.GetFileNameWithoutExtension(decision.LocalEpisode.Path);
            item.DownloadId = downloadId;

            if (decision.LocalEpisode.Episodes.Any() && decision.LocalEpisode.Episodes.Select(c => c.RegionNumber).Distinct().Count() == 1)
            {
                item.RegionNumber = decision.LocalEpisode.RegionNumber;
                item.Episodes = decision.LocalEpisode.Episodes;
            }

            item.ReleaseGroup = decision.LocalEpisode.ReleaseGroup;
            item.Quality = decision.LocalEpisode.Quality;
            item.Languages = decision.LocalEpisode.Languages;
            item.Size = GetItemFileSize(decision.LocalEpisode.Path);
            item.Rejections = decision.Rejections;
            item.IndexerFlags = (int)decision.LocalEpisode.IndexerFlags;
            item.ReleaseType = decision.LocalEpisode.ReleaseType;

            if (decision.LocalEpisode.Series != null)
            {
                item.Series = decision.LocalEpisode.Series;
            }

            _unmanagedDiskScanner?.EnrichItem(item);

            return item;
        }

        private ManualImportItem MapItem(RomFile romFile, Platform platform, string folderName, List<Game> games)
        {
            var item = new ManualImportItem();

            item.Path = Path.Combine(platform.Path, romFile.RelativePath);
            item.FolderName = folderName;
            item.RelativePath = romFile.RelativePath;
            item.Name = Path.GetFileNameWithoutExtension(romFile.Path);
            item.Series = platform;
            item.RegionNumber = romFile.RegionNumber;
            item.Episodes = games.Where(g => g.RomFileId == romFile.Id).ToList();
            item.ReleaseGroup = romFile.ReleaseGroup;
            item.Quality = romFile.Quality;
            item.Languages = romFile.Languages;
            item.IndexerFlags = (int)romFile.IndexerFlags;
            item.ReleaseType = romFile.ReleaseType;
            item.Size = GetItemFileSize(item.Path);
            item.Rejections = Enumerable.Empty<ImportRejection>();
            item.RomFileId = romFile.Id;

            _unmanagedDiskScanner?.EnrichItem(item);

            return item;
        }

        private string TryExtractNestedArchiveForManualImport(string archivePath)
        {
            if (string.IsNullOrWhiteSpace(archivePath) ||
                !File.Exists(archivePath) ||
                ArchiveRepackService.IsNonRomArchiveJunkFile(archivePath))
            {
                return null;
            }

            var parentDir = Path.GetDirectoryName(archivePath);
            var baseName = Path.GetFileNameWithoutExtension(archivePath);
            if (string.IsNullOrWhiteSpace(parentDir) || string.IsNullOrWhiteSpace(baseName))
            {
                return null;
            }

            var extractDir = Path.Combine(parentDir, baseName + "_extracted");

            try
            {
                if (Directory.Exists(extractDir) && Directory.EnumerateFiles(extractDir, "*", SearchOption.AllDirectories).Any())
                {
                    var existingArchives = Directory.GetFiles(extractDir, "*", SearchOption.AllDirectories)
                        .Where(f => ArchiveIntakeExtractor.IsExtractableArchiveFile(f) && !ArchiveRepackService.IsNonRomArchiveJunkFile(f))
                        .ToList();

                    if (existingArchives.Count == 0)
                    {
                        return extractDir;
                    }
                }

                Directory.CreateDirectory(extractDir);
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
                    logger: _logger);

                if (extractedFiles.Count == 0)
                {
                    if (Directory.Exists(extractDir) && !Directory.EnumerateFileSystemEntries(extractDir).Any())
                    {
                        Directory.Delete(extractDir, true);
                    }

                    return null;
                }

                foreach (var extractedFile in extractedFiles)
                {
                    if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(extractedFile)))
                    {
                        DiscSheetHelper.RepairSheetInPlaceIfNeeded(extractedFile);
                    }
                }

                return extractDir;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to extract archive '{0}' for manual import", archivePath);
                return null;
            }
        }

        private long GetItemFileSize(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) &&
                DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(path)) &&
                File.Exists(path))
            {
                return DiscSheetHelper.GetEffectiveFileSize(path);
            }

            if (!_diskProvider.FileExists(path) && !File.Exists(path))
            {
                return 0;
            }

            return _diskProvider.GetFileSize(path);
        }

        private void EnrichManualImportItem(ManualImportItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Path))
            {
                return;
            }

            try
            {
                RomIntakeCandidate candidate;
                if (item.Path.Contains(".zip#"))
                {
                    var parts = item.Path.Split(new[] { ".zip#" }, StringSplitOptions.None);
                    var zipPath = parts[0] + ".zip";
                    var entryName = parts[1];
                    if (!File.Exists(zipPath))
                    {
                        return;
                    }

                    using var archive = ZipFile.OpenRead(zipPath);
                    var entry = archive.GetEntry(entryName) ?? archive.Entries.FirstOrDefault(e => e.FullName == entryName || e.Name == Path.GetFileName(entryName));
                    if (entry == null)
                    {
                        return;
                    }

                    var crc32 = entry.Crc32.ToString("x8").ToLowerInvariant();
                    candidate = _romIntakePipeline.IdentifyFile(
                        Path.GetFileName(entry.Name),
                        new RomIntakeContext
                        {
                            PreferredPlatform = item.Series,
                            PrecomputedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["CRC32"] = crc32 },
                            CheckLibraryDuplicates = false,
                            AllowDiscConversionVerification = false
                        });
                }
                else
                {
                    if (!File.Exists(item.Path))
                    {
                        return;
                    }

                    candidate = _romIntakePipeline.IdentifyFile(
                        item.Path,
                        new RomIntakeContext
                        {
                            PreferredPlatform = item.Series,
                            CheckLibraryDuplicates = false,
                            AllowDiscConversionVerification = false
                        });
                }

                if (candidate == null)
                {
                    return;
                }

                item.Hashes = candidate.Hashes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                item.Series ??= candidate.ExistingPlatform;
                var isDatVerified = candidate.DatEntry != null;
                item.IsDatHashVerified = isDatVerified;
                item.IsHighConfidenceMatch = isDatVerified || candidate.Status == RomIntakeStatus.Bios;

                if (candidate.MatchedGame != null)
                {
                    if (item.IsHighConfidenceMatch || string.IsNullOrWhiteSpace(item.Name))
                    {
                        item.Name = candidate.MatchedGame.Title;
                    }

                    if (item.IsHighConfidenceMatch)
                    {
                        item.RegionNumber = candidate.MatchedGame.RegionNumber;
                        item.Episodes = new List<Game> { candidate.MatchedGame };
                    }
                    else
                    {
                        item.RegionNumber ??= candidate.MatchedGame.RegionNumber;
                        if (item.Episodes == null || item.Episodes.Count == 0)
                        {
                            item.Episodes = new List<Game> { candidate.MatchedGame };
                        }
                    }
                }
                else if (item.IsHighConfidenceMatch && !string.IsNullOrWhiteSpace(candidate.GameName))
                {
                    item.Name = candidate.GameName;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to enrich manual import item via intake pipeline for {0}", item.Path);
            }
        }

        private List<RomFile> GetExistingFilesForPlatform(int platformId, Dictionary<int, List<RomFile>> cache)
        {
            if (_mediaFileService == null || platformId <= 0)
            {
                return new List<RomFile>();
            }

            if (!cache.TryGetValue(platformId, out var existingFiles))
            {
                existingFiles = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
                cache[platformId] = existingFiles;
            }

            return existingFiles;
        }

        private static List<ImportRejection> AppendRejection(IEnumerable<ImportRejection> existing, ImportRejection rejection)
        {
            var list = existing?.ToList() ?? new List<ImportRejection>();
            if (!list.Any(r => r != null && r.Reason == rejection.Reason))
            {
                list.Add(rejection);
            }

            return list;
        }
    }
}
