using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles
{
    public interface ILibraryCompressionService
    {
    }

    public class LibraryCompressionService : ILibraryCompressionService, IExecute<ConvertPlatformCompressionCommand>
    {
        private static readonly HashSet<string> CompressibleDiscExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".cue", ".gdi", ".iso", ".gcm"
        };

        private static readonly HashSet<string> UnsupportedDiscCompressionSlugs = new(StringComparer.OrdinalIgnoreCase)
        {
            "wiiu", "ps3", "xbox360", "switch", "wiiueshop", "wiiuvc", "switcheshop", "3ds", "3dseshop", "3dsvc"
        };

        private static readonly Regex CueFileDirectiveRegex = new(
            @"^\s*FILE\s+(?:""(?<file>[^""]+)""|(?<file>\S+))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly IPlatformService _platformService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDiscCompressionService _discCompressionService;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public LibraryCompressionService(
            IPlatformService platformService,
            IMediaFileService mediaFileService,
            IDiscCompressionService discCompressionService,
            IDiskProvider diskProvider,
            Logger logger)
        {
            _platformService = platformService;
            _mediaFileService = mediaFileService;
            _discCompressionService = discCompressionService;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public static bool IsFileCompressionMismatched(RomFile romFile, Platform platform, out string reason)
        {
            reason = null;
            if (romFile == null || platform == null || string.IsNullOrWhiteSpace(romFile.RelativePath) || string.IsNullOrWhiteSpace(platform.Path))
            {
                return false;
            }

            var fullPath = Path.Combine(platform.Path, romFile.RelativePath);
            var ext = Path.GetExtension(fullPath)?.ToLowerInvariant() ?? string.Empty;
            var compressionEnabled = RomFileMovingService.IsPlatformCompressionEnabled(platform);
            var isDiscPlatform = PlatformCatalogService.IsDiscBasedPlatform(platform.TitleSlug, platform.Title);
            var isDiscCompressionSupported = isDiscPlatform && !UnsupportedDiscCompressionSlugs.Contains(platform.TitleSlug?.Trim() ?? string.Empty);

            if (compressionEnabled)
            {
                if (isDiscPlatform)
                {
                    if (!isDiscCompressionSupported)
                    {
                        return false;
                    }

                    if (fullPath.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase) || ext == ".chd" || ext == ".rvz")
                    {
                        return false;
                    }

                    if (CompressibleDiscExtensions.Contains(ext))
                    {
                        reason = "Uncompressed disc image — compression is enabled for this platform.";
                        return true;
                    }

                    return false;
                }

                if (RomFileMovingService.IsZipCompressibleRom(ext, platform, fullPath))
                {
                    reason = "Uncompressed ROM — compression is enabled for this platform.";
                    return true;
                }

                return false;
            }

            if (ext == ".zip")
            {
                if (File.Exists(fullPath) && ArchiveRepackService.IsSplitChipRomZip(fullPath, platform?.TitleSlug))
                {
                    return false;
                }

                reason = "Compressed .zip archive — compression is disabled for this platform.";
                return true;
            }

            if (isDiscCompressionSupported && (ext == ".chd" || ext == ".rvz"))
            {
                reason = $"Compressed {ext} disc image — compression is disabled for this platform.";
                return true;
            }

            return false;
        }

        public void Execute(ConvertPlatformCompressionCommand message)
        {
            if (message == null || message.PlatformId <= 0)
            {
                return;
            }

            var platform = _platformService.GetSeries(message.PlatformId);
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || !_diskProvider.FolderExists(platform.Path))
            {
                _logger.Warn("Cannot convert library compression for platform {0}: platform or path not found.", message.PlatformId);
                return;
            }

            var compressionEnabled = RomFileMovingService.IsPlatformCompressionEnabled(platform);
            var romFiles = _mediaFileService.GetFilesBySeries(platform.Id) ?? new List<RomFile>();
            if (message.RomFileIds != null && message.RomFileIds.Count > 0)
            {
                var idFilter = new HashSet<int>(message.RomFileIds);
                romFiles = romFiles.Where(f => idFilter.Contains(f.Id)).ToList();
            }

            var candidates = romFiles
                .Where(f => IsFileCompressionMismatched(f, platform, out _))
                .ToList();

            if (candidates.Count == 0)
            {
                _logger.ProgressInfo("No files require {0} on {1}.", compressionEnabled ? "compression" : "decompression", platform.Title);
                return;
            }

            _logger.ProgressInfo(
                "Starting {0} of {1} file(s) for {2}...",
                compressionEnabled ? "compression" : "decompression",
                candidates.Count,
                platform.Title);

            var converted = 0;
            var skipped = 0;
            var failed = 0;

            foreach (var romFile in candidates)
            {
                var fullPath = Path.Combine(platform.Path, romFile.RelativePath);
                if (!File.Exists(fullPath))
                {
                    skipped++;
                    continue;
                }

                try
                {
                    var ok = compressionEnabled
                        ? TryCompressRomFile(romFile, platform, fullPath)
                        : TryDecompressRomFile(romFile, platform, fullPath);

                    if (ok)
                    {
                        converted++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.Warn(ex, "Failed converting library file '{0}' for {1}.", fullPath, platform.Title);
                }

                Thread.Sleep(50);
            }

            _logger.ProgressInfo(
                "Completed library {0} for {1}: {2} converted, {3} skipped, {4} failed.",
                compressionEnabled ? "compression" : "decompression",
                platform.Title,
                converted,
                skipped,
                failed);
        }

        private bool TryCompressRomFile(RomFile romFile, Platform platform, string fullPath)
        {
            var ext = Path.GetExtension(fullPath)?.ToLowerInvariant() ?? string.Empty;
            var isDiscPlatform = PlatformCatalogService.IsDiscBasedPlatform(platform.TitleSlug, platform.Title);

            if (!isDiscPlatform && RomFileMovingService.IsZipCompressibleRom(ext, platform, fullPath))
            {
                if (!ArchiveRepackService.TryCompressFileToZipInPlace(fullPath, out var zipPath, _logger) ||
                    string.IsNullOrWhiteSpace(zipPath) ||
                    !File.Exists(zipPath))
                {
                    return false;
                }

                var zipInfo = new FileInfo(zipPath);
                if (zipInfo.Length <= 0)
                {
                    return false;
                }

                UpdateRomFileRecord(romFile, platform.Path, zipPath, zipInfo.Length);
                return true;
            }

            if (isDiscPlatform && CompressibleDiscExtensions.Contains(ext))
            {
                var companionTracks = ext == ".cue" ? ReadCueReferencedFiles(fullPath) : new List<string>();

                if (!_discCompressionService.CompressDisc(fullPath, platform.TitleSlug, out var compressedPath) ||
                    string.IsNullOrWhiteSpace(compressedPath) ||
                    !File.Exists(compressedPath))
                {
                    return false;
                }

                var compressedInfo = new FileInfo(compressedPath);
                if (compressedInfo.Length <= 0)
                {
                    return false;
                }

                UpdateRomFileRecord(romFile, platform.Path, compressedPath, compressedInfo.Length);

                if (!string.Equals(fullPath, compressedPath, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(fullPath);
                    foreach (var trackPath in companionTracks)
                    {
                        if (!string.Equals(trackPath, compressedPath, StringComparison.OrdinalIgnoreCase))
                        {
                            TryDeleteFile(trackPath);
                        }
                    }
                }

                return true;
            }

            return false;
        }

        private bool TryDecompressRomFile(RomFile romFile, Platform platform, string fullPath)
        {
            var ext = Path.GetExtension(fullPath)?.ToLowerInvariant() ?? string.Empty;
            var targetDir = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                return false;
            }

            if (ext == ".zip")
            {
                using var archive = ZipFile.OpenRead(fullPath);
                var romEntries = archive.Entries
                    .Where(e => !string.IsNullOrWhiteSpace(e.Name) &&
                                !e.FullName.EndsWith("/", StringComparison.Ordinal) &&
                                !e.FullName.EndsWith("\\", StringComparison.Ordinal) &&
                                !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name) &&
                                !ArchiveRepackService.IsNonRomArchiveJunkFile(e.FullName))
                    .ToList();

                if (romEntries.Count != 1)
                {
                    _logger.Debug("Skipping .zip decompression for '{0}': expected 1 ROM entry, found {1}.", fullPath, romEntries.Count);
                    return false;
                }

                var entry = romEntries[0];
                var extractedPath = Path.Combine(targetDir, Path.GetFileName(entry.Name));
                var tempExtractPath = extractedPath + ".tmp_" + Guid.NewGuid().ToString("N")[..8];

                try
                {
                    entry.ExtractToFile(tempExtractPath, overwrite: true);
                    var tempInfo = new FileInfo(tempExtractPath);
                    if (!tempInfo.Exists || tempInfo.Length <= 0)
                    {
                        TryDeleteFile(tempExtractPath);
                        return false;
                    }

                    if (File.Exists(extractedPath))
                    {
                        TryDeleteFile(extractedPath);
                    }

                    File.Move(tempExtractPath, extractedPath);
                }
                finally
                {
                    if (File.Exists(tempExtractPath))
                    {
                        TryDeleteFile(tempExtractPath);
                    }
                }

                archive.Dispose();

                var finalInfo = new FileInfo(extractedPath);
                if (!finalInfo.Exists || finalInfo.Length <= 0)
                {
                    return false;
                }

                UpdateRomFileRecord(romFile, platform.Path, extractedPath, finalInfo.Length);
                if (!string.Equals(fullPath, extractedPath, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(fullPath);
                }

                return true;
            }

            if (ext == ".chd" || ext == ".rvz")
            {
                var baseName = Path.GetFileNameWithoutExtension(fullPath);
                if (!_discCompressionService.DecompressDisc(fullPath, targetDir, out var primaryOutputPath, baseName, platform.TitleSlug) ||
                    string.IsNullOrWhiteSpace(primaryOutputPath) ||
                    !File.Exists(primaryOutputPath))
                {
                    return false;
                }

                var outputInfo = new FileInfo(primaryOutputPath);
                if (outputInfo.Length <= 0)
                {
                    return false;
                }

                UpdateRomFileRecord(romFile, platform.Path, primaryOutputPath, outputInfo.Length);
                if (!string.Equals(fullPath, primaryOutputPath, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(fullPath);
                }

                return true;
            }

            return false;
        }

        private void UpdateRomFileRecord(RomFile romFile, string platformPath, string newFullPath, long newSize)
        {
            romFile.RelativePath = Path.GetRelativePath(platformPath, newFullPath);
            romFile.Size = newSize;
            _mediaFileService.Update(romFile);
        }

        private static List<string> ReadCueReferencedFiles(string cuePath)
        {
            var results = new List<string>();
            var cueDir = Path.GetDirectoryName(cuePath);
            if (string.IsNullOrWhiteSpace(cueDir) || !File.Exists(cuePath))
            {
                return results;
            }

            try
            {
                foreach (var line in File.ReadLines(cuePath))
                {
                    var match = CueFileDirectiveRegex.Match(line);
                    if (!match.Success)
                    {
                        continue;
                    }

                    var refName = match.Groups["file"].Value.Trim();
                    if (string.IsNullOrWhiteSpace(refName))
                    {
                        continue;
                    }

                    var candidate = Path.GetFullPath(Path.Combine(cueDir, refName));
                    if (candidate.StartsWith(Path.GetFullPath(cueDir), StringComparison.OrdinalIgnoreCase) && File.Exists(candidate))
                    {
                        results.Add(candidate);
                    }
                }
            }
            catch
            {
                // Ignore malformed CUE files during companion cleanup
            }

            return results;
        }

        private void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    _diskProvider.DeleteFile(path);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to delete original file '{0}' after conversion.", path);
            }
        }
    }
}
