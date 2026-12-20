using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Disc;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace NzbDrone.Core.MediaFiles.Intake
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

        public static string ResolveCandidateArchivePath(IDiskProvider diskProvider, string path)
        {
            if (string.IsNullOrWhiteSpace(path) || diskProvider == null)
            {
                return string.Empty;
            }

            if (diskProvider.FileExists(path) &&
                ArchiveRepackService.IsArchiveExtension(Path.GetExtension(path)))
            {
                return path;
            }

            if (diskProvider.FolderExists(path))
            {
                return string.Empty;
            }

            foreach (var candidateExt in new[] { ".zip", ".7z", ".rar" })
            {
                var candidatePath = path + candidateExt;
                if (diskProvider.FileExists(candidatePath))
                {
                    return candidatePath;
                }
            }

            return string.Empty;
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

                    proc.WaitForExit(120000);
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

            string extractedPath = null;
            ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
            {
                if (extractedPath != null)
                {
                    return;
                }

                var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                if (!string.Equals(entryKey, normalizedTarget, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(Path.GetFileName(entryKey), targetFileName, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                using var entryStream = openStream();
                using var outputStream = File.Create(actualPath);
                entryStream.CopyTo(outputStream);
                extractedPath = actualPath;
            });

            if (!string.IsNullOrWhiteSpace(extractedPath) &&
                DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(extractedPath)))
            {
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

            var isStreamReaderFormat = fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                                       fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase) ||
                                       ext is ".tgz" or ".tbz2" or ".tb2" or ".gz" or ".bz2" or ".tar";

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
                                (recursive && filterNonRomJunkFiles && ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey)))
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
