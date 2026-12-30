using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles
{
    public partial class DiskScanService
    {
        public string[] GetVideoFiles(string path, bool allDirectories = true)
        {
            return GetVideoFilesInternal(path, allDirectories, null);
        }

        private string[] GetVideoFilesInternal(string path, bool allDirectories, HashSet<string> knownExistingFiles, string platformSlug = null, List<string> preloadedFiles = null)
        {
            _logger.Debug("Scanning '{0}' for ROM files", path);

            var filesOnDisk = preloadedFiles ?? _diskProvider.GetFiles(path, allDirectories).ToList();

            var mediaFileList = filesOnDisk.Where(file =>
            {
                var ext = Path.GetExtension(file);
                if (!MediaFileExtensions.Extensions.Contains(ext) && !DiscSheetHelper.IsDiscSheetExtension(ext))
                {
                    return false;
                }

                if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".7z", StringComparison.OrdinalIgnoreCase))
                {
                    if (knownExistingFiles != null && knownExistingFiles.Contains(file))
                    {
                        return true;
                    }

                    return !IsMultiGameCollectionArchive(file, platformSlug);
                }

                return true;
            }).ToList();

            var companionTracks = DiscSheetHelper.FindCompanionTrackFiles(mediaFileList);
            if (companionTracks.Count > 0)
            {
                mediaFileList = mediaFileList
                    .Where(f => !companionTracks.Contains(f))
                    .ToList();
            }

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, path);
            _logger.Debug("{0} ROM files were found in {1}", mediaFileList.Count, path);

            return mediaFileList.ToArray();
        }

        private bool IsMultiGameCollectionArchive(string zipPath, string platformSlug = null)
        {
            return Archive.ArchiveRepackService.IsMultiGameArchive(zipPath, _biosService, platformSlug);
        }

        public string[] GetNonVideoFiles(string path, bool allDirectories = true)
        {
            return GetNonVideoFilesInternal(path, allDirectories, null);
        }

        private string[] GetNonVideoFilesInternal(string path, bool allDirectories, List<string> preloadedFiles)
        {
            _logger.Debug("Scanning '{0}' for non-ROM files", path);

            var filesOnDisk = preloadedFiles ?? _diskProvider.GetFiles(path, allDirectories).ToList();

            var mediaFileList = filesOnDisk.Where(file => !MediaFileExtensions.Extensions.Contains(Path.GetExtension(file)))
                                           .ToList();

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, path);
            _logger.Debug("{0} non-ROM files were found in {1}", mediaFileList.Count, path);

            return mediaFileList.ToArray();
        }

        public List<string> FilterPaths(string basePath, IEnumerable<string> paths, bool filterExtras = true)
        {
            var filteredPaths = paths.Where(path => !ExcludedSubFoldersRegex.IsMatch(basePath.GetRelativePath(path)))
                        .Where(path => !ExcludedFilesRegex.IsMatch(Path.GetFileName(path)))
                        .Where(path => !IsBiosPathOrFile(basePath, path))
                        .ToList();

            if (filterExtras)
            {
                filteredPaths = filteredPaths.Where(path => !ExcludedExtrasSubFolderRegex.IsMatch(basePath.GetRelativePath(path)))
                                             .Where(path => !ExcludedExtraFilesRegex.IsMatch(Path.GetFileName(path)))
                                             .ToList();
            }

            return filteredPaths;
        }

        private bool IsBiosPathOrFile(string basePath, string path)
        {
            var fileName = Path.GetFileName(path);
            if (_biosService != null && _biosService.IsKnownBiosFileName(fileName))
            {
                return true;
            }

            if (RegionHelper.IsBios(fileName, null, null, path))
            {
                return true;
            }

            var relativePath = basePath.GetRelativePath(path);
            var segments = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            return segments.Any(s => s.Equals("bios", StringComparison.OrdinalIgnoreCase));
        }

        private (int ExtractedCount, List<string> DiscoveredFiles) ExtractCollectionArchives(Platform platform, HashSet<string> existingMappedFiles = null)
        {
            var archiveFiles = new List<string>();
            List<string> discoveredFiles = null;

            if (existingMappedFiles == null && _mediaFileService != null && platform.Id > 0)
            {
                try
                {
                    var mapped = _mediaFileService.GetFilesBySeries(platform.Id);
                    if (mapped != null && mapped.Count > 0)
                    {
                        existingMappedFiles = new HashSet<string>(
                            mapped.Select(f => Path.Combine(platform.Path, f.RelativePath)),
                            PathEqualityComparer.Instance);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to load existing mapped files for {0}", platform);
                }
            }

            if (_diskProvider.FolderExists(platform.Path))
            {
                discoveredFiles = _diskProvider.GetFiles(platform.Path, true).ToList();
                archiveFiles.AddRange(discoveredFiles
                    .Where(ArchiveIntakeExtractor.IsExtractableArchiveFile));
            }

            var trimmedPath = platform.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var folderName = Path.GetFileName(trimmedPath);
            var candidateArchives = new List<string>
            {
                trimmedPath + ".zip",
                trimmedPath + ".7z",
                trimmedPath + ".rar"
            };

            var rootFolder = _rootFolderService.GetBestRootFolderPath(platform.Path);
            if (!string.IsNullOrWhiteSpace(rootFolder) && _diskProvider.FolderExists(rootFolder))
            {
                candidateArchives.Add(Path.Combine(rootFolder, folderName + ".zip"));
                candidateArchives.Add(Path.Combine(rootFolder, folderName + ".7z"));
                candidateArchives.Add(Path.Combine(rootFolder, platform.CleanTitle + ".zip"));
                candidateArchives.Add(Path.Combine(rootFolder, platform.CleanTitle + ".7z"));
                candidateArchives.Add(Path.Combine(rootFolder, platform.Title + ".zip"));
                candidateArchives.Add(Path.Combine(rootFolder, platform.Title + ".7z"));

                if (!string.IsNullOrWhiteSpace(platform.TitleSlug))
                {
                    candidateArchives.Add(Path.Combine(rootFolder, platform.TitleSlug + ".zip"));
                    candidateArchives.Add(Path.Combine(rootFolder, platform.TitleSlug + ".7z"));
                }

                var platformAliases = PlatformCompatibilityValidator.GetAliasesForPlatform(platform.TitleSlug ?? platform.CleanTitle);
                foreach (var alias in platformAliases)
                {
                    candidateArchives.Add(Path.Combine(rootFolder, alias + ".zip"));
                    candidateArchives.Add(Path.Combine(rootFolder, alias + ".7z"));
                }
            }

            foreach (var cand in candidateArchives)
            {
                if (_diskProvider.FileExists(cand) && !archiveFiles.Contains(cand, PathEqualityComparer.Instance))
                {
                    archiveFiles.Add(cand);
                }
            }

            var archiveFileSet = new HashSet<string>(archiveFiles, PathEqualityComparer.Instance);
            var deleteOriginalAfterConversion = _configService != null && _configService.DeleteOriginalAfterConversion;
            var extractedCount = 0;

            foreach (var archiveFile in archiveFiles)
            {
                ProgressMessaging.ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

                if (existingMappedFiles != null && existingMappedFiles.Contains(archiveFile))
                {
                    continue;
                }

                var archiveFileName = Path.GetFileName(archiveFile);
                if (string.IsNullOrWhiteSpace(archiveFileName) ||
                    ExcludedFilesRegex.IsMatch(archiveFileName) ||
                    ExcludedSubFoldersRegex.IsMatch(archiveFile) ||
                    ArchiveRepackService.IsJunkEntry(archiveFile, archiveFileName))
                {
                    continue;
                }

                if (!ArchiveIntakeExtractor.IsExtractableArchiveFile(archiveFile) ||
                    ArchiveIntakeExtractor.IsSecondaryMultiPartRar(archiveFile, archiveFileSet))
                {
                    continue;
                }

                try
                {
                    extractedCount += ArchiveIntakeExtractor.ExtractCollectionArchive(
                        _diskProvider,
                        archiveFile,
                        platform,
                        _biosService,
                        deleteOriginalAfterConversion,
                        logger: _logger);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to extract collection archive '{0}' during disk scan for {1}", archiveFile, platform.Title);
                }
            }

            return (extractedCount, discoveredFiles);
        }

        public static List<string> FilteredSubFolderMatches(string subfolder)
        {
            var matches = new List<string>();

            foreach (var match in ExcludedSubFoldersRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            foreach (var match in ExcludedExtrasSubFolderRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            foreach (var match in ExcludedExtraFilesRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            return matches;
        }

        private void SetPermissions(string path)
        {
            if (!_configService.SetPermissionsLinux)
            {
                return;
            }

            try
            {
                _diskProvider.SetPermissions(path, _configService.ChmodFolder, _configService.ChownGroup);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to apply permissions to: " + path);
                _logger.Debug(ex, ex.Message);
            }
        }

        private void RemoveEmptyPlatformFolder(Platform platform)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path))
            {
                return;
            }

            // Preserve freshly provisioned platform/BIOS/region folders during the initial post-add scan.
            if (platform.Added > DateTime.UtcNow.AddMinutes(-5))
            {
                return;
            }

            if (_configService.DeleteEmptyFolders)
            {
                _diskProvider.RemoveEmptySubfolders(platform.Path);

                if (_diskProvider.FolderEmpty(platform.Path))
                {
                    _diskProvider.DeleteFolder(platform.Path, true);
                }
            }
        }

        private void MigrateLegacyRegionFolders(Platform platform, List<RomFile> preloadedMappedFiles = null)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || !_diskProvider.FolderExists(platform.Path))
            {
                return;
            }

            var hadLegacyFolder = false;
            var migratedPrefixes = new List<(string OldPrefix, string NewPrefix)>();

            foreach (var pair in RegionHelper.LegacyRegionFolderMappings)
            {
                var legacyPath = Path.Combine(platform.Path, pair.Key);
                if (!_diskProvider.FolderExists(legacyPath))
                {
                    continue;
                }

                hadLegacyFolder = true;
                var targetPath = Path.Combine(platform.Path, pair.Value);

                try
                {
                    if (_diskProvider.FolderEmpty(legacyPath))
                    {
                        _diskProvider.DeleteFolder(legacyPath, true);
                    }
                    else if (!_diskProvider.FolderExists(targetPath))
                    {
                        _diskProvider.MoveFolder(legacyPath, targetPath);
                        migratedPrefixes.Add((pair.Key, pair.Value));
                    }
                    else
                    {
                        foreach (var srcFile in _diskProvider.GetFiles(legacyPath, true))
                        {
                            var rel = Path.GetRelativePath(legacyPath, srcFile);
                            var destFile = Path.Combine(targetPath, rel);
                            var destDir = Path.GetDirectoryName(destFile);
                            if (!string.IsNullOrWhiteSpace(destDir) && !_diskProvider.FolderExists(destDir))
                            {
                                _diskProvider.CreateFolder(destDir);
                            }

                            if (!_diskProvider.FileExists(destFile))
                            {
                                _diskProvider.MoveFile(srcFile, destFile);
                            }
                        }

                        if (_diskProvider.GetFiles(legacyPath, true).Empty())
                        {
                            _diskProvider.DeleteFolder(legacyPath, true);
                        }

                        migratedPrefixes.Add((pair.Key, pair.Value));
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to migrate legacy region folder {0} to {1}", legacyPath, targetPath);
                }
            }

            if (_mediaFileService != null && platform.Id > 0)
            {
                try
                {
                    var migratedPairSet = migratedPrefixes.ToHashSet();
                    var mappedFiles = preloadedMappedFiles ?? _mediaFileService.GetFilesBySeries(platform.Id);
                    var updatedFiles = new List<RomFile>();
                    foreach (var file in mappedFiles)
                    {
                        if (string.IsNullOrWhiteSpace(file.RelativePath))
                        {
                            continue;
                        }

                        foreach (var pair in RegionHelper.LegacyRegionFolderMappings)
                        {
                            if (file.RelativePath.StartsWith(pair.Key + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                                file.RelativePath.StartsWith(pair.Key + "/", StringComparison.OrdinalIgnoreCase) ||
                                file.RelativePath.StartsWith(pair.Key + "\\", StringComparison.OrdinalIgnoreCase))
                            {
                                var suffix = file.RelativePath.Substring(pair.Key.Length)
                                    .TrimStart('/', '\\')
                                    .Replace('/', Path.DirectorySeparatorChar)
                                    .Replace('\\', Path.DirectorySeparatorChar);
                                var candidateRelativePath = Path.Combine(pair.Value, suffix);
                                var candidateFullPath = Path.Combine(platform.Path, candidateRelativePath);
                                if (migratedPairSet.Contains((pair.Key, pair.Value)) ||
                                    _diskProvider.FileExists(candidateFullPath))
                                {
                                    file.RelativePath = candidateRelativePath;
                                    updatedFiles.Add(file);
                                    break;
                                }
                            }
                        }
                    }

                    if (updatedFiles.Count > 0)
                    {
                        try
                        {
                            _mediaFileService.Update(updatedFiles);
                        }
                        catch (Exception batchEx)
                        {
                            _logger.Warn(batchEx, "Batch relative path update failed for {0}; retrying per-file updates", platform.Title);
                            foreach (var file in updatedFiles)
                            {
                                try
                                {
                                    _mediaFileService.Update(file);
                                }
                                catch (Exception itemEx)
                                {
                                    _logger.Debug(itemEx, "Unable to update migrated relative path for file {0}", file.Id);
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to update migrated relative paths for {0}", platform.Title);
                }
            }

            if (hadLegacyFolder && platform.RegionFolder && platform.Seasons != null)
            {
                foreach (var region in platform.Seasons.Where(r => r.Monitored && !HiddenRegionsHelper.IsRegionHidden(_configService, r.RegionNumber)))
                {
                    var regionName = MetadataSource.Game.GameCatalogProxy.GetRegionFolderName(region.RegionNumber);
                    if (!string.IsNullOrWhiteSpace(regionName))
                    {
                        var regionPath = Path.Combine(platform.Path, regionName);
                        if (!_diskProvider.FolderExists(regionPath))
                        {
                            _diskProvider.CreateFolder(regionPath);
                        }
                    }
                }
            }
        }
    }
}
