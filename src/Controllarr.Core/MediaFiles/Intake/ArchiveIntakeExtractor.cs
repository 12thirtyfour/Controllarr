using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using NLog;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace Controllarr.Core.MediaFiles.Intake
{
    public static class ArchiveIntakeExtractor
    {
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        public static readonly Regex SecondaryPartRarRegex = new Regex(
            @"\.part(?!0*1\.rar$)\d+\.rar$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static readonly Regex MultiPartRarRegex = new Regex(
            @"^(?<base>.+?)\.part\d+\.rar$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static readonly Regex LegacyRarPartRegex = new Regex(
            @"\.(?:rar|r\d{2,})$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool IsExtractableArchiveFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            if (filePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var ext = Path.GetExtension(filePath);
            return !string.IsNullOrWhiteSpace(ext) && FileExtensions.ArchiveExtensions.Contains(ext);
        }

        public static bool ShouldSkipExtractedExtension(string ext, HashSet<string> rejectedExtensions)
        {
            if (string.IsNullOrWhiteSpace(ext))
            {
                return false;
            }

            return FileExtensions.DangerousExtensions.Contains(ext) ||
                   FileExtensions.ExecutableExtensions.Contains(ext) ||
                   (rejectedExtensions != null && rejectedExtensions.Contains(ext));
        }

        public static bool IsSecondaryMultiPartRar(string filePath, ISet<string> allFileSet)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            if (SecondaryPartRarRegex.IsMatch(filePath))
            {
                return true;
            }

            var ext = Path.GetExtension(filePath);
            if (string.Equals(ext, ".r00", StringComparison.OrdinalIgnoreCase) && allFileSet != null)
            {
                var matchingRar = Path.ChangeExtension(filePath, ".rar");
                if (allFileSet.Contains(matchingRar))
                {
                    return true;
                }
            }

            return false;
        }

        public static List<FileInfo> GetArchiveVolumeFiles(FileInfo archiveFile)
        {
            var dir = archiveFile.DirectoryName;
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                return new List<FileInfo> { archiveFile };
            }

            var partMatch = MultiPartRarRegex.Match(archiveFile.Name);
            if (partMatch.Success)
            {
                var baseName = partMatch.Groups["base"].Value;
                return Directory.GetFiles(dir)
                    .Where(f =>
                    {
                        var m = MultiPartRarRegex.Match(Path.GetFileName(f));
                        return m.Success && string.Equals(m.Groups["base"].Value, baseName, StringComparison.OrdinalIgnoreCase);
                    })
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => new FileInfo(f))
                    .ToList();
            }

            if (string.Equals(archiveFile.Extension, ".rar", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(archiveFile.Extension, ".r00", StringComparison.OrdinalIgnoreCase))
            {
                var stem = Path.GetFileNameWithoutExtension(archiveFile.Name);
                var volumes = Directory.GetFiles(dir)
                    .Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase) &&
                                LegacyRarPartRegex.IsMatch(f))
                    .OrderBy(f => string.Equals(Path.GetExtension(f), ".rar", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => new FileInfo(f))
                    .ToList();

                if (volumes.Count > 0)
                {
                    return volumes;
                }
            }

            return new List<FileInfo> { archiveFile };
        }

        public static List<string> ListArchiveEntries(string archivePath, IReadOnlyList<FileInfo> volumeFiles = null)
        {
            var entries = new List<string>();
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return entries;
            }

            var fileName = Path.GetFileName(archivePath);
            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;

            if (IsStreamReaderArchiveFormat(fileName, ext))
            {
                try
                {
                    using var fs = File.OpenRead(archivePath);
                    using var reader = ReaderFactory.OpenReader(fs);
                    while (reader.MoveToNextEntry())
                    {
                        if (reader.Entry.IsDirectory)
                        {
                            continue;
                        }

                        var rawKey = ArchiveRepackService.NormalizeArchiveEntryPath(reader.Entry.Key);
                        var entryName = Path.GetFileName(rawKey);
                        if (string.IsNullOrWhiteSpace(rawKey) ||
                            (string.Equals(entryName, "data", StringComparison.OrdinalIgnoreCase) && ext is ".gz" or ".bz2"))
                        {
                            var fallbackName = Path.GetFileNameWithoutExtension(archivePath);
                            if (string.IsNullOrWhiteSpace(fallbackName))
                            {
                                continue;
                            }

                            rawKey = fallbackName;
                        }

                        entries.Add(rawKey);
                    }

                    return entries;
                }
                catch when (ext == ".tar")
                {
                    entries.Clear();
                }
            }

            if (volumeFiles != null && volumeFiles.Count > 1)
            {
                using var archive = ArchiveFactory.OpenArchive(volumeFiles);
                foreach (var entry in archive.Entries)
                {
                    if (!entry.IsDirectory && !string.IsNullOrWhiteSpace(entry.Key))
                    {
                        entries.Add(entry.Key);
                    }
                }

                return entries;
            }

            return ArchiveRepackService.ListArchiveEntryPaths(archivePath);
        }

        public static int ExtractCollectionArchive(
            IDiskProvider diskProvider,
            string archivePath,
            Platform platform,
            IBiosService biosService = null,
            bool deleteOriginalAfterConversion = false,
            HashSet<string> rejectedExtensions = null,
            Logger logger = null,
            int maxNestedDepth = 5)
        {
            if (diskProvider == null ||
                platform == null ||
                string.IsNullOrWhiteSpace(platform.Path) ||
                string.IsNullOrWhiteSpace(archivePath))
            {
                return 0;
            }

            var log = logger ?? StaticLogger;
            var archiveFileName = Path.GetFileName(archivePath);

            if (ArchiveRepackService.IsSplitChipRomZip(archivePath, platform.TitleSlug))
            {
                log.Debug("Skipping collection extraction for split-chip ROMset archive '{0}' ({1})", archiveFileName, platform.Title);
                return 0;
            }

            var volumeFiles = File.Exists(archivePath) ? GetArchiveVolumeFiles(new FileInfo(archivePath)) : null;
            var rawEntryPaths = ListArchiveEntries(archivePath, volumeFiles);
            if (rawEntryPaths.Count == 0)
            {
                return 0;
            }

            var normalizedEntries = rawEntryPaths
                .Select(raw => (Raw: raw, Normalized: ArchiveRepackService.NormalizeArchiveEntryPath(raw)))
                .Where(x => !string.IsNullOrWhiteSpace(x.Normalized))
                .ToList();

            var biosEntryKeys = new HashSet<string>(
                normalizedEntries
                    .Where(x =>
                    {
                        var name = Path.GetFileName(x.Normalized);
                        if (ArchiveRepackService.IsJunkEntry(x.Normalized, name))
                        {
                            return false;
                        }

                        if (biosService != null && biosService.IsKnownBiosFileName(name))
                        {
                            return true;
                        }

                        var segments = x.Normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
                        return segments.Any(s => string.Equals(s, "BIOS", StringComparison.OrdinalIgnoreCase));
                    })
                    .Select(x => x.Normalized),
                StringComparer.OrdinalIgnoreCase);

            var validExtensions = MediaFileExtensions.RomExtensions;
            var gameEntryKeys = normalizedEntries
                .Where(x =>
                {
                    var name = Path.GetFileName(x.Normalized);
                    if (ArchiveRepackService.IsJunkEntry(x.Normalized, name) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(x.Normalized))
                    {
                        return false;
                    }

                    var ext = Path.GetExtension(name);
                    return !ShouldSkipExtractedExtension(ext, rejectedExtensions) &&
                           (validExtensions.Contains(ext) ||
                            DiscSheetHelper.IsCompanionTrackExtension(ext) ||
                            IsExtractableArchiveFile(name));
                })
                .Select(x => x.Normalized)
                .ToList();

            var gameEntryKeySet = new HashSet<string>(gameEntryKeys, StringComparer.OrdinalIgnoreCase);
            var cueEntries = gameEntryKeys.Where(p => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(p))).ToList();
            var hasNestedArchives = gameEntryKeys.Any(p => IsExtractableArchiveFile(p));
            var isSingleMultiTrack = cueEntries.Count == 1 && !hasNestedArchives &&
                gameEntryKeys.Select(p => Path.GetDirectoryName(p.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty).Distinct().Count() <= 1;
            var isMultiGame = gameEntryKeys.Count > 1 && !isSingleMultiTrack;
            var isZipArchive = Path.GetExtension(archivePath).Equals(".zip", StringComparison.OrdinalIgnoreCase);

            var targetDirectory = Path.GetFullPath(platform.Path);
            if (!targetDirectory.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                targetDirectory += Path.DirectorySeparatorChar;
            }

            var isInsideSeriesPath = archivePath.StartsWith(targetDirectory, StringComparison.OrdinalIgnoreCase) ||
                                     platform.Path.IsParentPath(archivePath);

            var shouldExtract = isInsideSeriesPath
                ? (isMultiGame || isSingleMultiTrack || hasNestedArchives || !isZipArchive || (biosEntryKeys.Count > 0 && gameEntryKeys.Count == 0))
                : (isMultiGame || isSingleMultiTrack || hasNestedArchives || gameEntryKeys.Count > 0 || biosEntryKeys.Count > 0);

            if (biosEntryKeys.Count == 0 && !shouldExtract)
            {
                return 0;
            }

            if (shouldExtract)
            {
                log.ProgressInfo("Extracting {0} ROMs from collection archive: {1}", gameEntryKeys.Count, archiveFileName);
                if (!diskProvider.FolderExists(targetDirectory))
                {
                    diskProvider.CreateFolder(targetDirectory);
                }
            }

            var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(platform);
            var archiveBaseName = Path.GetFileNameWithoutExtension(archivePath);
            var savedThisRun = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nestedArchiveQueue = new Queue<(string ArchivePath, int Depth)>();
            var extractedCount = 0;

            EnumerateArchiveEntries(
                archivePath,
                volumeFiles,
                (rawKey, openStream) =>
                {
                    var normalizedKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryName = Path.GetFileName(normalizedKey);

                    if (biosEntryKeys.Contains(normalizedKey))
                    {
                        var targetBiosDirectory = Path.Combine(platform.Path, "BIOS");
                        if (!diskProvider.FolderExists(targetBiosDirectory))
                        {
                            diskProvider.CreateFolder(targetBiosDirectory);
                        }

                        var destBiosPath = Path.Combine(targetBiosDirectory, entryName);
                        try
                        {
                            using (var biosStream = openStream())
                            {
                                diskProvider.SaveStream(biosStream, destBiosPath);
                            }

                            biosService?.ProcessCandidateBiosFile(destBiosPath, platform, move: false);
                            log.Info("Extracted and verified collection BIOS {0} for {1}", entryName, platform.Title);
                        }
                        catch (Exception ex)
                        {
                            log.Debug(ex, "Failed to extract collection BIOS entry {0}", rawKey);
                        }
                    }

                    if (!shouldExtract || !gameEntryKeySet.Contains(normalizedKey))
                    {
                        return;
                    }

                    var relativeTarget = normalizedKey.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                    var segments = relativeTarget.Split(Path.DirectorySeparatorChar);
                    if (segments.Length > 1 &&
                        (string.Equals(segments[0], archiveBaseName, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(segments[0], platform.Title, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(segments[0], platform.CleanTitle, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(segments[0], platform.TitleSlug, StringComparison.OrdinalIgnoreCase)))
                    {
                        relativeTarget = string.Join(Path.DirectorySeparatorChar, segments.Skip(1));
                    }

                    if (isSingleMultiTrack && !relativeTarget.Contains(Path.DirectorySeparatorChar))
                    {
                        relativeTarget = Path.Combine(archiveBaseName, relativeTarget);
                    }
                    else if (isMultiGame && cueEntries.Count == 0)
                    {
                        var entryFileName = Path.GetFileName(relativeTarget);
                        var regionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(normalizedKey, entryFileName);
                        relativeTarget = Path.Combine(regionFolder, entryFileName);
                    }
                    else
                    {
                        var currentSegments = relativeTarget.Split(Path.DirectorySeparatorChar);
                        if (currentSegments.Length > 1 &&
                            RegionHelper.LegacyRegionFolderMappings.TryGetValue(currentSegments[0], out var canonicalRegionFolder))
                        {
                            currentSegments[0] = canonicalRegionFolder;
                            relativeTarget = string.Join(Path.DirectorySeparatorChar, currentSegments);
                        }
                    }

                    var destinationPath = Path.GetFullPath(Path.Combine(targetDirectory, relativeTarget));
                    if (!destinationPath.StartsWith(targetDirectory, StringComparison.OrdinalIgnoreCase))
                    {
                        log.Warn("Archive entry '{0}' attempts path traversal outside target directory. Skipping.", rawKey);
                        return;
                    }

                    var destDir = Path.GetDirectoryName(destinationPath);
                    if (!string.IsNullOrWhiteSpace(destDir) && !diskProvider.FolderExists(destDir))
                    {
                        diskProvider.CreateFolder(destDir);
                    }

                    var destExt = Path.GetExtension(destinationPath);
                    var isInnerArchive = IsExtractableArchiveFile(destinationPath);
                    if (isInnerArchive && destinationPath.PathEquals(archivePath))
                    {
                        destinationPath = Path.Combine(destDir ?? targetDirectory, Guid.NewGuid().ToString("N")[..8] + "_" + Path.GetFileName(destinationPath));
                    }

                    if (!diskProvider.FileExists(destinationPath) || savedThisRun.Contains(destinationPath))
                    {
                        using (var entryStream = openStream())
                        {
                            diskProvider.SaveStream(entryStream, destinationPath);
                        }

                        savedThisRun.Add(destinationPath);
                        extractedCount++;

                        if (isInnerArchive)
                        {
                            nestedArchiveQueue.Enqueue((destinationPath, 1));
                        }
                        else if (DiscSheetHelper.IsDiscSheetExtension(destExt) && File.Exists(destinationPath))
                        {
                            DiscSheetHelper.RepairSheetInPlaceIfNeeded(destinationPath);
                        }
                        else if (shouldCompress &&
                                 !isSingleMultiTrack &&
                                 RomFileMovingService.IsZipCompressibleRom(destExt, platform, destinationPath))
                        {
                            ArchiveRepackService.TryCompressFileToZipInPlace(destinationPath, out _, log);
                        }
                    }
                },
                log);

            if (shouldExtract)
            {
                log.Info("Extracted {0} ROMs from collection archive '{1}'", gameEntryKeys.Count, archiveFileName);

                var shouldDeleteSource = (isInsideSeriesPath && (isSingleMultiTrack || hasNestedArchives || !isZipArchive)) ||
                                         deleteOriginalAfterConversion;

                if (shouldDeleteSource)
                {
                    if (volumeFiles != null && volumeFiles.Count > 1)
                    {
                        foreach (var volume in volumeFiles)
                        {
                            if (diskProvider.FileExists(volume.FullName))
                            {
                                diskProvider.DeleteFile(volume.FullName);
                            }
                        }
                    }
                    else if (diskProvider.FileExists(archivePath))
                    {
                        diskProvider.DeleteFile(archivePath);
                    }
                }
            }

            while (nestedArchiveQueue.Count > 0)
            {
                var (innerArchivePath, depth) = nestedArchiveQueue.Dequeue();
                if (!diskProvider.FileExists(innerArchivePath))
                {
                    continue;
                }

                if (ArchiveRepackService.IsSplitChipRomZip(innerArchivePath, platform.TitleSlug))
                {
                    log.Debug("Keeping extracted split-chip ROMset archive intact: {0}", innerArchivePath);
                    continue;
                }

                try
                {
                    var innerVolumeFiles = File.Exists(innerArchivePath) ? GetArchiveVolumeFiles(new FileInfo(innerArchivePath)) : null;
                    var rawInnerPaths = ListArchiveEntries(innerArchivePath, innerVolumeFiles);
                    var validInnerPaths = rawInnerPaths
                        .Select(ArchiveRepackService.NormalizeArchiveEntryPath)
                        .Where(p =>
                        {
                            var name = Path.GetFileName(p);
                            if (ArchiveRepackService.IsJunkEntry(p, name) ||
                                ArchiveRepackService.IsNonRomArchiveJunkFile(p))
                            {
                                return false;
                            }

                            var ext = Path.GetExtension(name);
                            return !ShouldSkipExtractedExtension(ext, rejectedExtensions) &&
                                   (validExtensions.Contains(ext) ||
                                    DiscSheetHelper.IsCompanionTrackExtension(ext) ||
                                    IsExtractableArchiveFile(name));
                        })
                        .ToList();

                    if (validInnerPaths.Count == 0)
                    {
                        continue;
                    }

                    var validInnerSet = new HashSet<string>(validInnerPaths, StringComparer.OrdinalIgnoreCase);
                    var innerCueEntries = validInnerPaths.Where(p => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(p))).ToList();
                    var innerHasNestedArchives = validInnerPaths.Any(p => IsExtractableArchiveFile(p));
                    var isInnerZip = Path.GetExtension(innerArchivePath).Equals(".zip", StringComparison.OrdinalIgnoreCase);

                    var zipDir = Path.GetDirectoryName(innerArchivePath);
                    var zipBaseName = Path.GetFileNameWithoutExtension(innerArchivePath);

                    if (!innerHasNestedArchives &&
                        innerCueEntries.Count == 0 &&
                        validInnerPaths.Count == 1 &&
                        isInnerZip &&
                        shouldCompress &&
                        RomFileMovingService.IsZipCompressibleRom(Path.GetExtension(validInnerPaths[0]), platform))
                    {
                        ArchiveRepackService.SanitizeSingleRomZip(innerArchivePath);
                        continue;
                    }

                    var extractIntoSubfolder = !innerHasNestedArchives && (innerCueEntries.Count > 0 || validInnerPaths.Count > 1);
                    var targetRoot = extractIntoSubfolder ? Path.Combine(zipDir, zipBaseName) : zipDir;
                    var targetRootFull = Path.GetFullPath(targetRoot);
                    if (!targetRootFull.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    {
                        targetRootFull += Path.DirectorySeparatorChar;
                    }

                    if (!diskProvider.FolderExists(targetRoot))
                    {
                        diskProvider.CreateFolder(targetRoot);
                    }

                    var savedNested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    EnumerateArchiveEntries(
                        innerArchivePath,
                        innerVolumeFiles,
                        (rawKey, openStream) =>
                        {
                            var normalizedKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                            if (!validInnerSet.Contains(normalizedKey))
                            {
                                return;
                            }

                            var targetFileName = Path.GetFileName(normalizedKey);
                            var dest = Path.GetFullPath(Path.Combine(targetRootFull, targetFileName));
                            if (!dest.StartsWith(targetRootFull, StringComparison.OrdinalIgnoreCase))
                            {
                                log.Warn("Nested archive entry '{0}' attempts path traversal outside target directory. Skipping.", rawKey);
                                return;
                            }

                            var entryExt = Path.GetExtension(targetFileName);
                            var isInnerMostArchive = IsExtractableArchiveFile(targetFileName);

                            if (isInnerMostArchive && dest.PathEquals(innerArchivePath))
                            {
                                dest = Path.Combine(targetRoot, Guid.NewGuid().ToString("N")[..8] + "_" + targetFileName);
                            }

                            if (!diskProvider.FileExists(dest) || savedNested.Contains(dest))
                            {
                                using (var stream = openStream())
                                {
                                    diskProvider.SaveStream(stream, dest);
                                }

                                savedNested.Add(dest);
                                extractedCount++;

                                if (isInnerMostArchive)
                                {
                                    if (depth < maxNestedDepth)
                                    {
                                        nestedArchiveQueue.Enqueue((dest, depth + 1));
                                    }
                                }
                                else if (DiscSheetHelper.IsDiscSheetExtension(entryExt) && File.Exists(dest))
                                {
                                    DiscSheetHelper.RepairSheetInPlaceIfNeeded(dest);
                                }
                                else if (!extractIntoSubfolder &&
                                         shouldCompress &&
                                         RomFileMovingService.IsZipCompressibleRom(entryExt, platform, dest))
                                {
                                    ArchiveRepackService.TryCompressFileToZipInPlace(dest, out _, log);
                                }
                            }
                        },
                        log);

                    log.Info("Extracted {0} files from nested archive '{1}'", validInnerPaths.Count, Path.GetFileName(innerArchivePath));
                    if (diskProvider.FileExists(innerArchivePath))
                    {
                        diskProvider.DeleteFile(innerArchivePath);
                    }
                }
                catch (Exception ex)
                {
                    log.Debug(ex, "Failed to inspect nested archive '{0}'", innerArchivePath);
                }
            }

            return extractedCount;
        }

        public static void ExtractArchiveToDirectory(
            string archivePath,
            string destinationDirectory,
            IReadOnlyList<FileInfo> volumeFiles = null,
            HashSet<string> rejectedExtensions = null,
            bool recursive = false,
            int maxDepth = 5,
            bool deleteNestedSourceArchives = true,
            List<string> collectedFiles = null,
            Logger logger = null,
            bool filterNonRomJunkFiles = true)
        {
            ExtractArchiveInternal(
                archivePath,
                destinationDirectory,
                volumeFiles,
                rejectedExtensions,
                recursive,
                0,
                maxDepth,
                deleteNestedSourceArchives,
                deleteCurrentSource: false,
                collectedFiles,
                logger ?? StaticLogger,
                filterNonRomJunkFiles);
        }

        public static bool TryExtractArchiveWith7zCli(string archivePath, string destinationDirectory)
        {
            foreach (var exe in new[] { "7z", "7zz", "7za" })
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = $"x -y -o\"{destinationDirectory.TrimEnd('\\', '/')}\" \"{archivePath}\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    using var proc = Process.Start(psi);
                    if (proc == null)
                    {
                        continue;
                    }

                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(120000))
                    {
                        try
                        {
                            proc.Kill(entireProcessTree: true);
                        }
                        catch (Exception)
                        {
                            // Best effort process termination
                        }

                        continue;
                    }

                    if (proc.ExitCode == 0)
                    {
                        foreach (var file in Directory.GetFiles(destinationDirectory, "*", SearchOption.AllDirectories))
                        {
                            var fileName = Path.GetFileName(file);
                            if (ArchiveRepackService.IsJunkEntry(file, fileName))
                            {
                                try
                                {
                                    File.Delete(file);
                                }
                                catch (Exception)
                                {
                                    // Best effort junk cleanup
                                }
                            }
                        }

                        return true;
                    }
                }
                catch (Exception)
                {
                    // Try next 7z binary candidate
                }
            }

            return false;
        }

        public static string ExtractSingleArchiveEntry(
            string archivePath,
            string entryPath,
            string tempExtractDir,
            out List<string> companionEntries)
        {
            companionEntries = new List<string>();
            if (string.IsNullOrWhiteSpace(archivePath) ||
                string.IsNullOrWhiteSpace(entryPath) ||
                string.IsNullOrWhiteSpace(tempExtractDir) ||
                !File.Exists(archivePath))
            {
                return null;
            }

            Directory.CreateDirectory(tempExtractDir);
            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;
            var normalizedTarget = ArchiveRepackService.NormalizeArchiveEntryPath(entryPath);
            var targetFileName = Path.GetFileName(normalizedTarget);
            var actualPath = Path.Combine(tempExtractDir, targetFileName);

            if (ext == ".zip")
            {
                using var archive = ZipFile.OpenRead(archivePath);
                var entry = archive.GetEntry(entryPath) ??
                            archive.Entries.FirstOrDefault(e =>
                                string.Equals(ArchiveRepackService.NormalizeArchiveEntryPath(e.FullName), normalizedTarget, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(e.Name, targetFileName, StringComparison.OrdinalIgnoreCase));

                if (entry == null)
                {
                    return null;
                }

                entry.ExtractToFile(actualPath, true);

                if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(entry.Name)))
                {
                    companionEntries = ExtractCompanionDiscEntriesFromZip(archive, entry, tempExtractDir, actualPath);
                }

                return actualPath;
            }

            var isDiscSheet = DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(targetFileName));
            var normalizedDir = Path.GetDirectoryName(normalizedTarget)?.Replace('\\', '/') ?? string.Empty;
            var tempExtractRoot = Path.GetFullPath(tempExtractDir);
            if (!tempExtractRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                tempExtractRoot += Path.DirectorySeparatorChar;
            }

            string extractedPath = null;
            var extractedCompanions = new List<string>();
            ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
            {
                var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                var entryName = Path.GetFileName(entryKey);
                var isTarget = extractedPath == null &&
                               (string.Equals(entryKey, normalizedTarget, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(entryName, targetFileName, StringComparison.OrdinalIgnoreCase));

                if (isTarget)
                {
                    using var entryStream = openStream();
                    using var outputStream = File.Create(actualPath);
                    entryStream.CopyTo(outputStream);
                    extractedPath = actualPath;
                    return;
                }

                if (!isDiscSheet)
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(entryName) ||
                    ArchiveRepackService.IsJunkEntry(entryKey, entryName) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey) ||
                    !DiscSheetHelper.IsCompanionTrackExtension(Path.GetExtension(entryName)))
                {
                    return;
                }

                var entryDir = Path.GetDirectoryName(entryKey)?.Replace('\\', '/') ?? string.Empty;
                var isSameSubtree = string.Equals(entryDir, normalizedDir, StringComparison.OrdinalIgnoreCase) ||
                                    (!string.IsNullOrEmpty(normalizedDir) &&
                                     entryDir.StartsWith(normalizedDir + "/", StringComparison.OrdinalIgnoreCase));
                if (!isSameSubtree)
                {
                    return;
                }

                var relativeSibling = !string.IsNullOrEmpty(normalizedDir) &&
                                      entryKey.StartsWith(normalizedDir + "/", StringComparison.OrdinalIgnoreCase)
                    ? entryKey.Substring(normalizedDir.Length + 1)
                    : entryName;

                var destPath = Path.GetFullPath(Path.Combine(tempExtractRoot, relativeSibling.Replace('/', Path.DirectorySeparatorChar)));
                if (!destPath.StartsWith(tempExtractRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var destParent = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                {
                    Directory.CreateDirectory(destParent);
                }

                using var companionStream = openStream();
                using var companionOutput = File.Create(destPath);
                companionStream.CopyTo(companionOutput);
                extractedCompanions.Add(rawKey);
            });

            if (!string.IsNullOrWhiteSpace(extractedPath) && isDiscSheet)
            {
                companionEntries = extractedCompanions;
                DiscSheetHelper.RepairSheetInPlaceIfNeeded(extractedPath);
            }

            return extractedPath;
        }

        private static void ExtractArchiveInternal(
            string archivePath,
            string destinationDirectory,
            IReadOnlyList<FileInfo> volumeFiles,
            HashSet<string> rejectedExtensions,
            bool recursive,
            int depth,
            int maxDepth,
            bool deleteNestedSourceArchives,
            bool deleteCurrentSource,
            List<string> collectedFiles,
            Logger logger,
            bool filterNonRomJunkFiles)
        {
            if (depth > maxDepth || string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return;
            }

            Directory.CreateDirectory(destinationDirectory);
            var destRootFull = Path.GetFullPath(destinationDirectory);
            if (!destRootFull.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                destRootFull += Path.DirectorySeparatorChar;
            }

            var fileName = Path.GetFileName(archivePath);
            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;
            var newlyExtracted = new List<string>();
            var newlyExtractedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var isStreamReaderFormat = IsStreamReaderArchiveFormat(fileName, ext);

            var extractedViaStreamReader = false;
            if (isStreamReaderFormat)
            {
                try
                {
                    using var fs = File.OpenRead(archivePath);
                    using var reader = ReaderFactory.OpenReader(fs);
                    while (reader.MoveToNextEntry())
                    {
                        if (reader.Entry.IsDirectory)
                        {
                            continue;
                        }

                        var rawKey = ArchiveRepackService.NormalizeArchiveEntryPath(reader.Entry.Key);
                        var entryName = Path.GetFileName(rawKey);
                        if (string.IsNullOrWhiteSpace(rawKey) || (string.Equals(entryName, "data", StringComparison.OrdinalIgnoreCase) && ext is ".gz" or ".bz2"))
                        {
                            var fallbackName = Path.GetFileNameWithoutExtension(archivePath);
                            if (string.IsNullOrWhiteSpace(fallbackName))
                            {
                                continue;
                            }

                            rawKey = fallbackName;
                            entryName = fallbackName;
                        }

                        if (ArchiveRepackService.IsJunkEntry(rawKey, entryName) ||
                            (filterNonRomJunkFiles && ArchiveRepackService.IsNonRomArchiveJunkFile(rawKey)))
                        {
                            continue;
                        }

                        var entryExt = Path.GetExtension(entryName);
                        if (ShouldSkipExtractedExtension(entryExt, rejectedExtensions))
                        {
                            continue;
                        }

                        var destPath = ArchiveRepackService.ToSafeExtractPath(destRootFull, rawKey, preserveRelativePaths: true);
                        if (string.IsNullOrWhiteSpace(destPath))
                        {
                            continue;
                        }

                        var destParent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                        {
                            Directory.CreateDirectory(destParent);
                        }

                        reader.WriteEntryToFile(destPath, new ExtractionOptions { ExtractFullPath = false, Overwrite = true });
                        if (newlyExtractedSet.Add(destPath))
                        {
                            newlyExtracted.Add(destPath);
                        }
                    }

                    extractedViaStreamReader = true;
                }
                catch when (ext == ".tar")
                {
                    // Fall back to ArchiveFactory for plain .tar if reader fails
                }
            }

            if (!extractedViaStreamReader && ArchiveRepackService.IsArchiveExtension(ext))
            {
                try
                {
                    ArchiveRepackService.ForEachArchiveEntry(
                        archivePath,
                        (rawKey, openStream) =>
                        {
                            var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                            var entryName = Path.GetFileName(entryKey);
                            if (ArchiveRepackService.IsJunkEntry(entryKey, entryName) ||
                                (filterNonRomJunkFiles && ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey)))
                            {
                                return;
                            }

                            var entryExt = Path.GetExtension(entryName);
                            if (ShouldSkipExtractedExtension(entryExt, rejectedExtensions))
                            {
                                return;
                            }

                            var destPath = ArchiveRepackService.ToSafeExtractPath(destRootFull, entryKey, preserveRelativePaths: true);
                            if (string.IsNullOrWhiteSpace(destPath))
                            {
                                return;
                            }

                            var destParent = Path.GetDirectoryName(destPath);
                            if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                            {
                                Directory.CreateDirectory(destParent);
                            }

                            using var entryStream = openStream();
                            using var outputStream = File.Create(destPath);
                            entryStream.CopyTo(outputStream);

                            if (newlyExtractedSet.Add(destPath))
                            {
                                newlyExtracted.Add(destPath);
                            }
                        },
                        volumeFiles);
                }
                catch (Exception) when (ext is ".rar" or ".7z")
                {
                    if (!TryExtractArchiveWith7zCli(archivePath, destRootFull))
                    {
                        throw;
                    }

                    foreach (var extractedFile in Directory.GetFiles(destRootFull, "*", SearchOption.AllDirectories))
                    {
                        if (newlyExtractedSet.Add(extractedFile))
                        {
                            newlyExtracted.Add(extractedFile);
                        }
                    }
                }
            }

            if (deleteCurrentSource && File.Exists(archivePath))
            {
                try
                {
                    File.Delete(archivePath);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    logger?.Trace(ex, "Unable to delete nested archive {0} after extraction", archivePath);
                }
            }

            if (!recursive)
            {
                if (collectedFiles != null)
                {
                    collectedFiles.AddRange(newlyExtracted);
                }

                return;
            }

            foreach (var extractedPath in newlyExtracted)
            {
                if (IsExtractableArchiveFile(extractedPath) && depth < maxDepth)
                {
                    var extractedDir = Path.GetDirectoryName(extractedPath) ?? destinationDirectory;
                    var nestedTargetDir = Path.Combine(
                        extractedDir,
                        Path.GetFileNameWithoutExtension(extractedPath) + "_extracted");
                    if (File.Exists(nestedTargetDir))
                    {
                        nestedTargetDir = Path.Combine(
                            extractedDir,
                            Path.GetFileNameWithoutExtension(extractedPath) + "_extracted_" + Guid.NewGuid().ToString("N")[..6]);
                    }

                    ExtractArchiveInternal(
                        extractedPath,
                        nestedTargetDir,
                        volumeFiles: null,
                        rejectedExtensions,
                        recursive: true,
                        depth + 1,
                        maxDepth,
                        deleteNestedSourceArchives,
                        deleteCurrentSource: deleteNestedSourceArchives,
                        collectedFiles,
                        logger,
                        filterNonRomJunkFiles);
                }
                else
                {
                    if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(extractedPath)))
                    {
                        DiscSheetHelper.RepairSheetInPlaceIfNeeded(extractedPath);
                    }

                    collectedFiles?.Add(extractedPath);
                }
            }
        }

        private static bool IsStreamReaderArchiveFormat(string fileName, string ext)
        {
            return fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                   fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase) ||
                   ext is ".tgz" or ".tbz2" or ".tb2" or ".gz" or ".bz2" or ".tar";
        }

        private static void EnumerateArchiveEntries(
            string archivePath,
            IReadOnlyList<FileInfo> volumeFiles,
            Action<string, Func<Stream>> onEntry,
            Logger logger)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || onEntry == null || !File.Exists(archivePath))
            {
                return;
            }

            var fileName = Path.GetFileName(archivePath);
            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;

            if (IsStreamReaderArchiveFormat(fileName, ext))
            {
                try
                {
                    using var fs = File.OpenRead(archivePath);
                    using var reader = ReaderFactory.OpenReader(fs);
                    while (reader.MoveToNextEntry())
                    {
                        if (reader.Entry.IsDirectory)
                        {
                            continue;
                        }

                        var rawKey = ArchiveRepackService.NormalizeArchiveEntryPath(reader.Entry.Key);
                        var entryName = Path.GetFileName(rawKey);
                        if (string.IsNullOrWhiteSpace(rawKey) ||
                            (string.Equals(entryName, "data", StringComparison.OrdinalIgnoreCase) && ext is ".gz" or ".bz2"))
                        {
                            var fallbackName = Path.GetFileNameWithoutExtension(archivePath);
                            if (string.IsNullOrWhiteSpace(fallbackName))
                            {
                                continue;
                            }

                            rawKey = fallbackName;
                        }

                        onEntry(rawKey, () => reader.OpenEntryStream());
                    }

                    return;
                }
                catch when (ext == ".tar")
                {
                    // Fall back to ArchiveFactory for plain .tar if reader fails
                }
            }

            if (!ArchiveRepackService.IsArchiveExtension(ext))
            {
                return;
            }

            try
            {
                ArchiveRepackService.ForEachArchiveEntry(archivePath, onEntry, volumeFiles);
            }
            catch (Exception) when (ext is ".rar" or ".7z")
            {
                var tempFallbackDir = Path.Combine(Path.GetTempPath(), "controllarr_7z_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempFallbackDir);
                try
                {
                    if (!TryExtractArchiveWith7zCli(archivePath, tempFallbackDir))
                    {
                        throw;
                    }

                    foreach (var extractedFile in Directory.GetFiles(tempFallbackDir, "*", SearchOption.AllDirectories))
                    {
                        var relativeKey = Path.GetRelativePath(tempFallbackDir, extractedFile);
                        onEntry(relativeKey, () => File.OpenRead(extractedFile));
                    }
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(tempFallbackDir))
                        {
                            Directory.Delete(tempFallbackDir, true);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        logger?.Trace(ex, "Unable to clean up 7z fallback temp directory '{0}'", tempFallbackDir);
                    }
                }
            }
        }

        private static List<string> ExtractCompanionDiscEntriesFromZip(
            ZipArchive archive,
            ZipArchiveEntry sheetEntry,
            string tempExtractDir,
            string extractedSheetPath)
        {
            var extracted = new List<string>();
            if (archive == null || sheetEntry == null || string.IsNullOrWhiteSpace(tempExtractDir))
            {
                return extracted;
            }

            var sheetFullKey = sheetEntry.FullName.Replace('\\', '/');
            var sheetDir = Path.GetDirectoryName(sheetFullKey)?.Replace('\\', '/') ?? string.Empty;
            var trackReferenceNames = new HashSet<string>(
                DiscSheetHelper.ParseTrackReferences(extractedSheetPath)
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrWhiteSpace(n)),
                StringComparer.OrdinalIgnoreCase);

            var tempExtractRoot = Path.GetFullPath(tempExtractDir);
            if (!tempExtractRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                tempExtractRoot += Path.DirectorySeparatorChar;
            }

            foreach (var sibling in archive.Entries)
            {
                if (sibling == sheetEntry ||
                    ArchiveRepackService.IsJunkEntry(sibling.FullName, sibling.Name) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(sibling.FullName))
                {
                    continue;
                }

                var siblingExt = Path.GetExtension(sibling.Name);
                if (!DiscSheetHelper.IsCompanionTrackExtension(siblingExt) &&
                    !trackReferenceNames.Contains(sibling.Name))
                {
                    continue;
                }

                var siblingFullKey = sibling.FullName.Replace('\\', '/');
                var siblingDir = Path.GetDirectoryName(siblingFullKey)?.Replace('\\', '/') ?? string.Empty;
                var isSameSubtree = string.Equals(siblingDir, sheetDir, StringComparison.OrdinalIgnoreCase) ||
                                    (!string.IsNullOrEmpty(sheetDir) &&
                                     siblingDir.StartsWith(sheetDir + "/", StringComparison.OrdinalIgnoreCase));

                if (!isSameSubtree && !trackReferenceNames.Contains(sibling.Name))
                {
                    continue;
                }

                var relativeSibling = !string.IsNullOrEmpty(sheetDir) &&
                                      siblingFullKey.StartsWith(sheetDir + "/", StringComparison.OrdinalIgnoreCase)
                    ? siblingFullKey.Substring(sheetDir.Length + 1)
                    : sibling.Name;

                var destPath = Path.GetFullPath(Path.Combine(tempExtractRoot, relativeSibling.Replace('/', Path.DirectorySeparatorChar)));
                if (!destPath.StartsWith(tempExtractRoot, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var destParent = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                {
                    Directory.CreateDirectory(destParent);
                }

                sibling.ExtractToFile(destPath, true);
                extracted.Add(sibling.FullName);
            }

            DiscSheetHelper.RepairSheetInPlaceIfNeeded(extractedSheetPath);
            return extracted;
        }
    }
}
