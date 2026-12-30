using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Controllarr.Core.Bios;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Disc;
using NLog;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace Controllarr.Core.MediaFiles.Archive
{
    public interface IArchiveRepackService
    {
        void RepackArchive(string archivePath);
        void SyncSingleRomEntryName(string archivePath);
    }

    public class ArchiveRepackService : IArchiveRepackService
    {
        private const int MaxInspectionArchiveDepth = 4;
        private const long MaxNestedZipMemoryBytes = 50L * 1024 * 1024;

        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();
        private static readonly Lazy<string> NativeSevenZipExecutable = new Lazy<string>(FindNativeSevenZipExecutable);

        private readonly Logger _logger;

        public ArchiveRepackService(Logger logger)
        {
            _logger = logger;
        }

        public void RepackArchive(string archivePath)
        {
            using (var readArchive = ZipFile.OpenRead(archivePath))
            {
                var hasHeaderedSmc = readArchive.Entries.Any(entry =>
                    entry.Name.EndsWith(".smc", StringComparison.InvariantCultureIgnoreCase) &&
                    entry.Length % 1024 == 512);

                if (!hasHeaderedSmc)
                {
                    return;
                }
            }

            using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Update))
            {
                var entries = archive.Entries.ToList();
                foreach (var entry in entries)
                {
                    if (!entry.Name.EndsWith(".smc", StringComparison.InvariantCultureIgnoreCase) ||
                        entry.Length % 1024 != 512)
                    {
                        continue;
                    }

                    _logger.Debug("Stripping 512-byte copier header from {0}", entry.Name);
                    var newEntryName = Path.GetFileNameWithoutExtension(entry.Name) + ".sfc";
                    var newEntry = archive.CreateEntry(newEntryName, CompressionLevel.Optimal);

                    using (var sourceStream = entry.Open())
                    using (var destStream = newEntry.Open())
                    {
                        var header = new byte[512];
                        var skipped = 0;
                        while (skipped < 512)
                        {
                            var read = sourceStream.Read(header, skipped, 512 - skipped);
                            if (read == 0)
                            {
                                break;
                            }

                            skipped += read;
                        }

                        sourceStream.CopyTo(destStream, 81920);
                    }

                    entry.Delete();
                }
            }
        }

        private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".zip", ".7z", ".rar"
        };

        private static readonly string[] NonRomArchiveJunkSuffixes =
        {
            "_jp2.zip",
            "_raw_jp2.zip",
            "_orig_jp2.tar",
            "_images.zip",
            "_files.xml",
            ".html.gz",
            ".htm.gz",
            ".json.gz",
            ".txt.gz",
            ".xml.gz",
            ".svg.gz",
            ".pdf.gz",
            ".log.gz"
        };

        private static readonly HashSet<string> NonRomBonusDirectorySegments = new(StringComparer.OrdinalIgnoreCase)
        {
            "raw scans", "scans", "manuals", "manual", "artwork", "boxart", "covers",
            "soundtrack", "ost", "wallpapers", "extras", "bonus"
        };

        private static readonly Regex NonRomBonusArchiveRegex = new(
            @"(?:^|[\s._-])(?:instruction[\s._-]+manual|manual|menu[\s._-]+themes?|raw[\s._-]+scans?|box[\s._-]*art|cover[\s._-]*art|soundtrack|ost|strategy[\s._-]+guide|wallpapers?)(?:$|[\s._-])|^(?:dlc|scans|artwork|covers|extras)$|^\[r?logs\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SplitRomChipExtensionRegex = new(
            @"^\.(?:[pmscv]\d{1,2}[a-z]?|ep\d{1,2}|sp\d{1,2}|rom\d*)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SplitRomChipFileNameRegex = new(
            @"[-_](?:[pmscv]\d{1,2}[a-z]?|ep\d{1,2}|sp\d{1,2})\.(?:bin|rom)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> MultiChipRomSetPlatformSlugs = new(StringComparer.OrdinalIgnoreCase)
        {
            "neogeo",
            "neo-geo",
            "mame",
            "arcade",
            "fbneo",
            "fba",
            "cps1",
            "cps2",
            "cps3",
            "naomi",
            "atomiswave"
        };

        private static readonly string[] NonRomArchiveJunkMarkers =
        {
            "_scandata.",
            "_chocr.",
            "_hocr_",
            "_djvu.",
            "_abbyy.",
            "_meta."
        };

        public void SyncSingleRomEntryName(string archivePath)
        {
            SanitizeSingleRomZip(archivePath);
        }

        public static bool IsArchiveExtension(string extension)
        {
            return !string.IsNullOrWhiteSpace(extension) && ArchiveExtensions.Contains(extension);
        }

        public static bool IsSplitRomChipExtension(string extension)
        {
            return !string.IsNullOrWhiteSpace(extension) && SplitRomChipExtensionRegex.IsMatch(extension);
        }

        public static bool IsMultiChipRomSetPlatform(string platformSlug)
        {
            return !string.IsNullOrWhiteSpace(platformSlug) &&
                   MultiChipRomSetPlatformSlugs.Contains(platformSlug.Trim());
        }

        public static bool IsSplitChipRomZip(string archivePath, string platformSlug = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath) ||
                !archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(archivePath))
            {
                return false;
            }

            try
            {
                using var archive = ZipFile.OpenRead(archivePath);
                var hasSplitChip = false;
                var hasDiscSheet = false;
                var nonJunkCount = 0;

                foreach (var entry in archive.Entries)
                {
                    if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\") ||
                        IsJunkEntry(entry.FullName, entry.Name) || IsNonRomArchiveJunkFile(entry.FullName))
                    {
                        continue;
                    }

                    nonJunkCount++;
                    var ext = Path.GetExtension(entry.Name);
                    if (IsArchiveExtension(ext))
                    {
                        return false;
                    }

                    if (DiscSheetHelper.IsDiscSheetExtension(ext))
                    {
                        hasDiscSheet = true;
                    }

                    if (IsSplitRomChipExtension(ext) || SplitRomChipFileNameRegex.IsMatch(entry.Name))
                    {
                        hasSplitChip = true;
                    }
                }

                return hasSplitChip || (IsMultiChipRomSetPlatform(platformSlug) && nonJunkCount > 0 && !hasDiscSheet);
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Failed to inspect split-chip ROM zip {0}", archivePath);
                return false;
            }
        }

        public static bool IsNonRomArchiveJunkFile(string pathOrName)
        {
            if (string.IsNullOrWhiteSpace(pathOrName))
            {
                return false;
            }

            var normalized = pathOrName.Replace('\\', '/');
            var fileName = Path.GetFileName(normalized);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            foreach (var suffix in NonRomArchiveJunkSuffixes)
            {
                if (fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            foreach (var marker in NonRomArchiveJunkMarkers)
            {
                if (fileName.Contains(marker, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            var ext = Path.GetExtension(fileName);
            if (IsArchiveExtension(ext))
            {
                var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
                for (var i = 0; i < segments.Length - 1; i++)
                {
                    if (NonRomBonusDirectorySegments.Contains(segments[i].Trim()))
                    {
                        return true;
                    }
                }

                var stem = Path.GetFileNameWithoutExtension(fileName);
                if (!string.IsNullOrWhiteSpace(stem) && NonRomBonusArchiveRegex.IsMatch(stem))
                {
                    return true;
                }
            }

            return false;
        }

        public static string NormalizeArchiveEntryPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            return rawPath.Replace('\\', '/').TrimStart('/');
        }

        public static string ToSafeExtractPath(string targetDirFull, string rawEntryPath, bool preserveRelativePaths)
        {
            if (string.IsNullOrWhiteSpace(targetDirFull) || string.IsNullOrWhiteSpace(rawEntryPath))
            {
                return null;
            }

            var normalizedRoot = Path.GetFullPath(targetDirFull);
            if (!normalizedRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                normalizedRoot += Path.DirectorySeparatorChar;
            }

            var normalizedEntry = NormalizeArchiveEntryPath(rawEntryPath);
            if (string.IsNullOrWhiteSpace(normalizedEntry))
            {
                return null;
            }

            var relativeOrName = preserveRelativePaths
                ? normalizedEntry.Replace('/', Path.DirectorySeparatorChar)
                : Path.GetFileName(normalizedEntry);

            if (string.IsNullOrWhiteSpace(relativeOrName))
            {
                return null;
            }

            var destPath = Path.GetFullPath(Path.Combine(normalizedRoot, relativeOrName));
            if (!destPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return destPath;
        }

        public static List<string> ListArchiveEntryPaths(string archivePath)
        {
            var entryPaths = new List<string>();
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return entryPaths;
            }

            var extension = Path.GetExtension(archivePath);
            if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var zipArchive = ZipFile.OpenRead(archivePath);
                    foreach (var entry in zipArchive.Entries)
                    {
                        if (!entry.FullName.EndsWith("/") && !entry.FullName.EndsWith("\\"))
                        {
                            entryPaths.Add(entry.FullName);
                        }
                    }

                    return entryPaths;
                }
                catch (InvalidDataException)
                {
                    entryPaths.Clear();
                }
            }

            if (IsArchiveExtension(extension))
            {
                using var archive = ArchiveFactory.OpenArchive(archivePath);
                foreach (var entry in archive.Entries)
                {
                    if (!entry.IsDirectory && !string.IsNullOrWhiteSpace(entry.Key))
                    {
                        entryPaths.Add(entry.Key);
                    }
                }
            }

            return entryPaths;
        }

        public static void ForEachArchiveEntry(
            string archivePath,
            Action<string, Func<Stream>> onEntry,
            IReadOnlyList<FileInfo> volumeFiles = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || onEntry == null || !File.Exists(archivePath))
            {
                return;
            }

            var hasMultiVolume = volumeFiles != null && volumeFiles.Count > 1;
            var extension = Path.GetExtension(archivePath);

            if (!hasMultiVolume && extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var zipArchive = ZipFile.OpenRead(archivePath);
                    foreach (var entry in zipArchive.Entries)
                    {
                        if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                        {
                            continue;
                        }

                        onEntry(entry.FullName, () => entry.Open());
                    }

                    return;
                }
                catch (InvalidDataException)
                {
                    // Fall through to SharpCompress for Deflate64 / LZMA / BZip2 / ZIP64 variants
                }
            }

            if ((extension.Equals(".7z", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".rar", StringComparison.OrdinalIgnoreCase)) &&
                TryExtractWithNativeSevenZip(archivePath, onEntry))
            {
                return;
            }

            using var archive = hasMultiVolume
                ? ArchiveFactory.OpenArchive(volumeFiles)
                : ArchiveFactory.OpenArchive(archivePath);

            if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
            {
                IReader reader = null;
                try
                {
                    reader = archive.ExtractAllEntries();
                }
                catch (NotSupportedException)
                {
                }
                catch (SharpCompressException)
                {
                }

                if (reader != null)
                {
                    using (reader)
                    {
                        while (reader.MoveToNextEntry())
                        {
                            if (reader.Entry.IsDirectory || string.IsNullOrWhiteSpace(reader.Entry.Key))
                            {
                                continue;
                            }

                            onEntry(reader.Entry.Key, () => reader.OpenEntryStream());
                        }
                    }

                    return;
                }
            }

            foreach (var entry in archive.Entries)
            {
                if (entry.IsDirectory || string.IsNullOrWhiteSpace(entry.Key))
                {
                    continue;
                }

                onEntry(entry.Key, () => entry.OpenEntryStream());
            }
        }

        private static string FindNativeSevenZipExecutable()
        {
            var candidates = OperatingSystem.IsWindows()
                ? new[]
                {
                    @"C:\Program Files\7-Zip\7z.exe",
                    @"C:\Program Files (x86)\7-Zip\7z.exe",
                    "7zz.exe",
                    "7z.exe",
                    "7za.exe"
                }
                : new[]
                {
                    "/usr/bin/7zz",
                    "/usr/bin/7z",
                    "/usr/bin/7za",
                    "/usr/local/bin/7zz",
                    "/usr/local/bin/7z",
                    "7zz",
                    "7z",
                    "7za"
                };

            foreach (var candidate in candidates)
            {
                try
                {
                    if (Path.IsPathRooted(candidate) && !File.Exists(candidate))
                    {
                        continue;
                    }

                    var psi = new ProcessStartInfo
                    {
                        FileName = candidate,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    psi.ArgumentList.Add("-h");

                    using var process = Process.Start(psi);
                    if (process == null)
                    {
                        continue;
                    }

                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    if (process.WaitForExit(3000) && process.ExitCode == 0)
                    {
                        return candidate;
                    }
                }
                catch (Exception ex)
                {
                    StaticLogger.Trace(ex, "Probe failed for native 7z binary");
                }
            }

            return null;
        }

        public static bool TryExtractArchiveWithNativeSevenZip(
            string archivePath,
            string targetDir,
            CancellationToken cancellationToken = default)
        {
            var exe = NativeSevenZipExecutable.Value;
            if (string.IsNullOrWhiteSpace(exe) || string.IsNullOrWhiteSpace(targetDir) || !File.Exists(archivePath))
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                Directory.CreateDirectory(targetDir);

                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                psi.ArgumentList.Add("x");
                psi.ArgumentList.Add("-y");
                psi.ArgumentList.Add("-mmt=on");
                psi.ArgumentList.Add("-bd");
                psi.ArgumentList.Add($"-o{targetDir}");
                psi.ArgumentList.Add(archivePath);

                using var process = Process.Start(psi);
                if (process == null)
                {
                    return false;
                }

                using var cancelReg = cancellationToken.Register(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill(true);
                        }
                    }
                    catch (Exception)
                    {
                        // Best-effort cancellation kill
                    }
                });

                var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
                var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
                process.WaitForExit();
                stdoutTask.GetAwaiter().GetResult();
                stderrTask.GetAwaiter().GetResult();

                cancellationToken.ThrowIfCancellationRequested();
                return process.ExitCode == 0;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is IOException)
            {
                return false;
            }
        }

        private static bool TryExtractWithNativeSevenZip(string archivePath, Action<string, Func<Stream>> onEntry)
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_7z_{Guid.NewGuid():N}");
            try
            {
                if (!TryExtractArchiveWithNativeSevenZip(archivePath, tempDir))
                {
                    return false;
                }

                foreach (var extractedFile in Directory.EnumerateFiles(tempDir, "*", SearchOption.AllDirectories))
                {
                    var relativeKey = Path.GetRelativePath(tempDir, extractedFile).Replace('\\', '/');
                    onEntry(relativeKey, () => File.OpenRead(extractedFile));
                }

                return true;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is IOException)
            {
                return false;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    StaticLogger.Trace(ex, "Unable to clean up 7z temp directory {0}", tempDir);
                }
            }
        }

        public static bool HasNestedArchiveEntries(string archivePath)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return false;
            }

            try
            {
                foreach (var rawPath in ListArchiveEntryPaths(archivePath))
                {
                    var fullName = NormalizeArchiveEntryPath(rawPath);
                    var name = Path.GetFileName(fullName);
                    if (IsJunkEntry(fullName, name) || IsNonRomArchiveJunkFile(fullName))
                    {
                        continue;
                    }

                    if (IsExtractableEntryName(name))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Failed to inspect nested archive entries in {0}", archivePath);
            }

            return false;
        }

        private static bool IsExtractableEntryName(string entryName)
        {
            if (string.IsNullOrWhiteSpace(entryName))
            {
                return false;
            }

            if (entryName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                entryName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var ext = Path.GetExtension(entryName);
            return IsArchiveExtension(ext) ||
                   (!string.IsNullOrWhiteSpace(ext) && FileExtensions.ArchiveExtensions.Contains(ext));
        }

        public static bool HasValidRomEntries(string archivePath, IBiosService biosService = null)
        {
            return HasValidRomEntries(archivePath, biosService, 0);
        }

        private static bool HasValidRomEntries(string archivePath, IBiosService biosService, int depth)
        {
            if (depth > MaxInspectionArchiveDepth || string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return false;
            }

            try
            {
                var extension = Path.GetExtension(archivePath);
                if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        using var fs = File.OpenRead(archivePath);
                        return HasValidRomEntriesInZipStream(fs, biosService, depth);
                    }
                    catch (InvalidDataException)
                    {
                        // Fall through to SharpCompress for unsupported ZIP compression modes
                    }
                }

                if (IsArchiveExtension(extension))
                {
                    using var archive = ArchiveFactory.OpenArchive(archivePath);
                    var inspectInnerViaStream = !archive.IsSolid;

                    foreach (var entry in archive.Entries)
                    {
                        if (entry.IsDirectory || string.IsNullOrWhiteSpace(entry.Key))
                        {
                            continue;
                        }

                        var fullName = NormalizeArchiveEntryPath(entry.Key);
                        var name = Path.GetFileName(fullName);
                        if (IsJunkEntry(fullName, name) || IsNonRomArchiveJunkFile(fullName))
                        {
                            continue;
                        }

                        if ((biosService != null && biosService.IsKnownBiosFileName(name)) ||
                            RegionHelper.IsBios(name, null, null, fullName))
                        {
                            continue;
                        }

                        var ext = Path.GetExtension(name);
                        if (IsArchiveExtension(ext))
                        {
                            if (inspectInnerViaStream &&
                                ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                                depth < MaxInspectionArchiveDepth &&
                                entry.Size <= MaxNestedZipMemoryBytes)
                            {
                                try
                                {
                                    using var entryStream = entry.OpenEntryStream();
                                    using var ms = new MemoryStream();
                                    entryStream.CopyTo(ms);
                                    ms.Position = 0;
                                    if (HasValidRomEntriesInZipStream(ms, biosService, depth + 1))
                                    {
                                        return true;
                                    }

                                    continue;
                                }
                                catch (Exception ex)
                                {
                                    StaticLogger.Trace(ex, "Failed to inspect nested zip entry in {0}", archivePath);
                                    return true;
                                }
                            }

                            return true;
                        }

                        if (MediaFileExtensions.RomExtensions.Contains(ext) || IsSplitRomChipExtension(ext))
                        {
                            return true;
                        }
                    }

                    return false;
                }
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Failed to inspect archive entries in {0}", archivePath);
            }

            return false;
        }

        private static bool HasValidRomEntriesInZipStream(Stream stream, IBiosService biosService, int depth)
        {
            if (depth > MaxInspectionArchiveDepth || stream == null)
            {
                return false;
            }

            using var zipArchive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            foreach (var entry in zipArchive.Entries)
            {
                if (IsJunkEntry(entry.FullName, entry.Name) || IsNonRomArchiveJunkFile(entry.FullName))
                {
                    continue;
                }

                if ((biosService != null && biosService.IsKnownBiosFileName(entry.Name)) ||
                    RegionHelper.IsBios(entry.Name, null, null, entry.FullName))
                {
                    continue;
                }

                var ext = Path.GetExtension(entry.Name);
                if (IsArchiveExtension(ext))
                {
                    if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                        depth < MaxInspectionArchiveDepth &&
                        entry.Length <= MaxNestedZipMemoryBytes)
                    {
                        try
                        {
                            using var entryStream = entry.Open();
                            using var ms = new MemoryStream();
                            entryStream.CopyTo(ms);
                            ms.Position = 0;
                            if (HasValidRomEntriesInZipStream(ms, biosService, depth + 1))
                            {
                                return true;
                            }

                            continue;
                        }
                        catch (Exception ex)
                        {
                            StaticLogger.Trace(ex, "Failed to inspect zip stream for valid ROM entries");
                            return true;
                        }
                    }

                    return true;
                }

                if (MediaFileExtensions.RomExtensions.Contains(ext) || IsSplitRomChipExtension(ext))
                {
                    return true;
                }
            }

            return false;
        }

        public static string ResolvePrimaryRomFile(IEnumerable<string> romFiles)
        {
            if (romFiles == null)
            {
                return null;
            }

            var list = romFiles
                .Where(f => !string.IsNullOrWhiteSpace(f) && File.Exists(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (list.Count == 0)
            {
                return null;
            }

            var sheets = list
                .Where(f => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(f)))
                .ToList();

            var preferredSheet = SelectPreferredSingleSheet(sheets);
            if (!string.IsNullOrWhiteSpace(preferredSheet))
            {
                return preferredSheet;
            }

            if (sheets.Count > 1)
            {
                return null;
            }

            if (list.Count == 1)
            {
                return list[0];
            }

            return null;
        }

        private static string SelectPreferredSingleSheet(List<string> sheets)
        {
            if (sheets == null || sheets.Count == 0)
            {
                return null;
            }

            if (sheets.Count == 1)
            {
                return sheets[0];
            }

            var distinctDirs = sheets
                .Select(s => Path.GetDirectoryName(s) ?? string.Empty)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            var distinctBaseNames = sheets
                .Select(s => Path.GetFileNameWithoutExtension(s) ?? string.Empty)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();

            if (distinctDirs != 1 || distinctBaseNames != 1)
            {
                return null;
            }

            return sheets
                .OrderBy(s =>
                {
                    var ext = Path.GetExtension(s)?.ToLowerInvariant();
                    return ext == ".cue" ? 0 : (ext == ".gdi" ? 1 : 2);
                })
                .First();
        }

        public static bool IsMultiGameArchive(string archivePath, IBiosService biosService = null, string platformSlug = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return false;
            }

            if (IsSplitChipRomZip(archivePath, platformSlug))
            {
                return false;
            }

            try
            {
                var entryFullNames = ListArchiveEntryPaths(archivePath);
                if (entryFullNames.Count == 0)
                {
                    return false;
                }

                var gameEntries = new List<string>();
                foreach (var fullName in entryFullNames)
                {
                    var normalized = NormalizeArchiveEntryPath(fullName);
                    var name = Path.GetFileName(normalized);
                    if (IsJunkEntry(normalized, name) || IsNonRomArchiveJunkFile(normalized))
                    {
                        continue;
                    }

                    if ((biosService != null && biosService.IsKnownBiosFileName(name)) ||
                        RegionHelper.IsBios(name, null, null, normalized))
                    {
                        continue;
                    }

                    var ext = Path.GetExtension(name);
                    if (IsArchiveExtension(ext))
                    {
                        return true;
                    }

                    if (MediaFileExtensions.RomExtensions.Contains(ext))
                    {
                        gameEntries.Add(normalized);
                    }
                }

                if (gameEntries.Count <= 1)
                {
                    return false;
                }

                var cueCount = 0;
                string singleCueDir = null;
                var allSameDir = true;
                string firstDir = null;

                foreach (var fullName in gameEntries)
                {
                    var ext = Path.GetExtension(fullName);
                    if (ext.Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".gdi", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".ccd", StringComparison.OrdinalIgnoreCase))
                    {
                        cueCount++;
                    }

                    var dir = Path.GetDirectoryName(fullName) ?? string.Empty;
                    if (firstDir == null)
                    {
                        firstDir = dir;
                    }
                    else if (!string.Equals(firstDir, dir, StringComparison.OrdinalIgnoreCase))
                    {
                        allSameDir = false;
                    }

                    if (cueCount == 1 && singleCueDir == null)
                    {
                        singleCueDir = dir;
                    }
                }

                var isSingleMultiTrack = cueCount == 1 && allSameDir;
                return !isSingleMultiTrack;
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Failed to evaluate multi-game archive {0}", archivePath);
                return false;
            }
        }

        private static readonly HashSet<string> MarkdownDocumentationStems = new(StringComparer.OrdinalIgnoreCase)
        {
            "README",
            "CHANGELOG",
            "CHANGES",
            "HISTORY",
            "LICENSE",
            "LICENCE",
            "COPYING",
            "CONTRIBUTING",
            "CODE_OF_CONDUCT",
            "SECURITY",
            "AUTHORS",
            "CREDITS",
            "NOTICE",
            "NOTES",
            "TODO",
            "FAQ",
            "INSTALL",
            "USAGE",
            "INFO"
        };

        public static bool IsMarkdownDocumentationFile(string fileNameOrPath)
        {
            if (string.IsNullOrWhiteSpace(fileNameOrPath))
            {
                return false;
            }

            var fileName = Path.GetFileName(fileNameOrPath);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            if (!string.Equals(Path.GetExtension(fileName), ".md", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var stem = Path.GetFileNameWithoutExtension(fileName);
            return !string.IsNullOrWhiteSpace(stem) && MarkdownDocumentationStems.Contains(stem);
        }

        public static bool IsJunkEntry(string fullName, string entryName)
        {
            if (string.IsNullOrWhiteSpace(entryName) || string.IsNullOrWhiteSpace(fullName))
            {
                return true;
            }

            if (fullName.EndsWith("/") || fullName.EndsWith("\\"))
            {
                return true;
            }

            return fullName.IndexOf("__MACOSX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   entryName.StartsWith(".", StringComparison.Ordinal) ||
                   entryName.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) ||
                   entryName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                   IsMarkdownDocumentationFile(entryName);
        }

        public static bool SanitizeSingleRomZip(string archivePath)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return false;
            }

            var expectedBaseName = Path.GetFileNameWithoutExtension(archivePath);
            if (string.IsNullOrWhiteSpace(expectedBaseName))
            {
                return false;
            }

            try
            {
                using (var archive = ZipFile.OpenRead(archivePath))
                {
                    var nonDirEntries = archive.Entries
                        .Where(e => !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\"))
                        .ToList();

                    if (nonDirEntries.Count == 1)
                    {
                        var onlyEntry = nonDirEntries[0];
                        var onlyExt = Path.GetExtension(onlyEntry.Name);
                        if (!IsJunkEntry(onlyEntry.FullName, onlyEntry.Name) &&
                            !IsArchiveExtension(onlyExt) &&
                            MediaFileExtensions.RomExtensions.Contains(onlyExt) &&
                            string.Equals(onlyEntry.FullName, expectedBaseName + onlyExt, StringComparison.Ordinal))
                        {
                            return false;
                        }
                    }
                }
            }
            catch (InvalidDataException)
            {
                // Fall through to repack via SharpCompress
            }

            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr_repack_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                if (!TryUnwrapSingleRomFromArchive(archivePath, tempDir, out var romPath))
                {
                    return false;
                }

                var romExt = Path.GetExtension(romPath);
                var expectedEntryName = expectedBaseName + romExt;
                var tempZipPath = Path.Combine(tempDir, "repacked.zip");

                using (var newArchive = ZipFile.Open(tempZipPath, ZipArchiveMode.Create))
                {
                    newArchive.CreateEntryFromFile(romPath, expectedEntryName, CompressionLevel.Optimal);
                }

                if (File.Exists(tempZipPath) && new FileInfo(tempZipPath).Length > 0)
                {
                    File.Copy(tempZipPath, archivePath, overwrite: true);
                    return true;
                }

                return false;
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        StaticLogger.Trace(ex, "Unable to clean up zip sanitization temp directory {0}", tempDir);
                    }
                }
            }
        }

        public static bool TryUnwrapSingleRomFromArchive(string archivePath, string workingDirectory, out string extractedRomPath, int maxDepth = 5)
        {
            extractedRomPath = null;
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath) || string.IsNullOrWhiteSpace(workingDirectory))
            {
                return false;
            }

            var romFiles = new List<string>();
            ExtractArchiveRecursive(archivePath, workingDirectory, 0, maxDepth, romFiles, preserveRelativePaths: false, includeCompanionTracks: false);

            if (romFiles.Count != 1)
            {
                return false;
            }

            extractedRomPath = romFiles[0];
            return true;
        }

        public static bool TryUnwrapGameFromArchive(
            string archivePath,
            string workingDirectory,
            out string primaryRomPath,
            out List<string> companionTrackPaths,
            int maxDepth = 5)
        {
            primaryRomPath = null;
            companionTrackPaths = new List<string>();

            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath) || string.IsNullOrWhiteSpace(workingDirectory))
            {
                return false;
            }

            var extractedFiles = new List<string>();
            ExtractArchiveRecursive(archivePath, workingDirectory, 0, maxDepth, extractedFiles, preserveRelativePaths: true, includeCompanionTracks: true);

            if (extractedFiles.Count == 0)
            {
                return false;
            }

            var sheets = extractedFiles
                .Where(f => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(f)))
                .ToList();

            var candidateSheet = SelectPreferredSingleSheet(sheets);
            if (!string.IsNullOrWhiteSpace(candidateSheet))
            {
                var sheetDir = Path.GetDirectoryName(candidateSheet) ?? string.Empty;
                var resolvedTracks = DiscSheetHelper.ResolveTrackFiles(candidateSheet);
                var resolvedTrackSet = new HashSet<string>(resolvedTracks.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);

                var hasForeignFiles = extractedFiles.Any(f =>
                    !string.Equals(f, candidateSheet, StringComparison.OrdinalIgnoreCase) &&
                    !resolvedTrackSet.Contains(Path.GetFullPath(f)) &&
                    !string.Equals(Path.GetDirectoryName(f) ?? string.Empty, sheetDir, StringComparison.OrdinalIgnoreCase));

                if (!hasForeignFiles)
                {
                    primaryRomPath = candidateSheet;
                    var trackSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var track in resolvedTracks)
                    {
                        if (!string.Equals(track, primaryRomPath, StringComparison.OrdinalIgnoreCase) && trackSet.Add(track))
                        {
                            companionTrackPaths.Add(track);
                        }
                    }

                    foreach (var file in extractedFiles)
                    {
                        if (!string.Equals(file, primaryRomPath, StringComparison.OrdinalIgnoreCase) &&
                            DiscSheetHelper.IsCompanionTrackExtension(Path.GetExtension(file)) &&
                            trackSet.Add(file))
                        {
                            companionTrackPaths.Add(file);
                        }
                    }

                    return true;
                }

                return false;
            }

            if (sheets.Count > 1)
            {
                return false;
            }

            var romCandidates = extractedFiles
                .Where(f => MediaFileExtensions.RomExtensions.Contains(Path.GetExtension(f)))
                .ToList();

            if (romCandidates.Count == 1)
            {
                primaryRomPath = romCandidates[0];
                return true;
            }

            return false;
        }

        public static bool TryCompressFileToZipInPlace(string sourceFilePath, out string zipFilePath, Logger logger = null)
        {
            zipFilePath = sourceFilePath;
            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                return false;
            }

            var targetZipPath = Path.ChangeExtension(sourceFilePath, ".zip");
            if (string.Equals(sourceFilePath, targetZipPath, StringComparison.OrdinalIgnoreCase))
            {
                zipFilePath = sourceFilePath;
                return true;
            }

            try
            {
                if (File.Exists(targetZipPath))
                {
                    File.Delete(targetZipPath);
                }

                using (var zipArchive = ZipFile.Open(targetZipPath, ZipArchiveMode.Create))
                {
                    zipArchive.CreateEntryFromFile(sourceFilePath, Path.GetFileName(sourceFilePath), CompressionLevel.Optimal);
                }

                if (File.Exists(targetZipPath))
                {
                    File.Delete(sourceFilePath);
                    zipFilePath = targetZipPath;
                    return true;
                }
            }
            catch (Exception ex)
            {
                logger?.Debug(ex, "Unable to compress ROM '{0}' to zip", sourceFilePath);

                try
                {
                    if (File.Exists(sourceFilePath) && File.Exists(targetZipPath))
                    {
                        File.Delete(targetZipPath);
                    }
                }
                catch (Exception cleanupEx) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    StaticLogger.Trace(cleanupEx, "Unable to remove partial zip {0}", targetZipPath);
                }
            }

            zipFilePath = sourceFilePath;
            return false;
        }

        private static void ExtractArchiveRecursive(
            string archivePath,
            string targetDir,
            int depth,
            int maxDepth,
            List<string> collectedRomFiles,
            bool preserveRelativePaths = false,
            bool includeCompanionTracks = false)
        {
            if (depth > maxDepth || !File.Exists(archivePath))
            {
                return;
            }

            Directory.CreateDirectory(targetDir);
            var ext = Path.GetExtension(archivePath);
            if (!IsArchiveExtension(ext))
            {
                return;
            }

            var extractedEntries = new List<string>();
            var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var entryToDest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
            {
                var entryKey = NormalizeArchiveEntryPath(rawKey);
                var entryName = Path.GetFileName(entryKey);
                if (IsJunkEntry(entryKey, entryName) ||
                    (includeCompanionTracks && RegionHelper.IsBios(entryName, null, null, entryKey)))
                {
                    return;
                }

                var entryExt = Path.GetExtension(entryName);
                var isSupportedContent = IsArchiveExtension(entryExt) ||
                                         MediaFileExtensions.RomExtensions.Contains(entryExt) ||
                                         (includeCompanionTracks && DiscSheetHelper.IsCompanionTrackExtension(entryExt));
                if (!isSupportedContent)
                {
                    return;
                }

                if (!entryToDest.TryGetValue(entryKey, out var destPath))
                {
                    destPath = ToSafeExtractPath(targetDir, entryKey, preserveRelativePaths);
                    if (string.IsNullOrWhiteSpace(destPath))
                    {
                        return;
                    }

                    if (!usedPaths.Add(destPath) || File.Exists(destPath))
                    {
                        var destParentForDup = Path.GetDirectoryName(destPath) ?? targetDir;
                        destPath = Path.Combine(destParentForDup, Guid.NewGuid().ToString("N") + "_" + entryName);
                        usedPaths.Add(destPath);
                    }

                    entryToDest[entryKey] = destPath;
                    extractedEntries.Add(destPath);
                }

                var parentDir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrWhiteSpace(parentDir) && !Directory.Exists(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                }

                using (var entryStream = openStream())
                using (var outputStream = File.Create(destPath))
                {
                    entryStream.CopyTo(outputStream);
                }
            });

            foreach (var extractedPath in extractedEntries)
            {
                var extractedExt = Path.GetExtension(extractedPath);
                if (IsArchiveExtension(extractedExt))
                {
                    if (depth < maxDepth)
                    {
                        var nestedDir = Path.Combine(targetDir, "nested_" + Guid.NewGuid().ToString("N"));
                        ExtractArchiveRecursive(extractedPath, nestedDir, depth + 1, maxDepth, collectedRomFiles, preserveRelativePaths, includeCompanionTracks);
                    }
                }
                else if (MediaFileExtensions.RomExtensions.Contains(extractedExt) ||
                         (includeCompanionTracks && DiscSheetHelper.IsCompanionTrackExtension(extractedExt)))
                {
                    collectedRomFiles.Add(extractedPath);
                }
            }
        }
    }
}
