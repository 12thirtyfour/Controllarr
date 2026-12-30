using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Games.Launcher
{
    public partial class GameLauncherService
    {
        private static bool TryFindIntellivisionBiosFiles(string resolvedBiosPath, out (string FilePath, string EntryName)[] files)
        {
            files = Array.Empty<(string, string)>();
            if (string.IsNullOrWhiteSpace(resolvedBiosPath) ||
                resolvedBiosPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var dir = Path.GetDirectoryName(resolvedBiosPath);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return false;
            }

            string[] names = { "exec.bin", "grom.bin", "ecs.bin", "ivoice.bin" };
            var found = names
                .Select(name => (FilePath: Path.Combine(dir, name), EntryName: name))
                .Where(x => File.Exists(x.FilePath))
                .ToArray();

            if (!found.Any(x => x.EntryName.Equals("exec.bin", StringComparison.OrdinalIgnoreCase)) ||
                !found.Any(x => x.EntryName.Equals("grom.bin", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            files = found;
            return true;
        }

        private static bool TryFindNdsBiosFiles(string resolvedBiosPath, out (string FilePath, string EntryName)[] files)
        {
            files = Array.Empty<(string, string)>();
            if (string.IsNullOrWhiteSpace(resolvedBiosPath) ||
                resolvedBiosPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var dir = Path.GetDirectoryName(resolvedBiosPath);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return false;
            }

            string[] names =
            {
                "bios7.bin", "bios9.bin", "firmware.bin",
                "dsi_bios7.bin", "dsi_bios9.bin", "dsi_firmware.bin", "dsi_nand.bin"
            };
            var found = names
                .Select(name => (FilePath: Path.Combine(dir, name), EntryName: name))
                .Where(x => File.Exists(x.FilePath))
                .ToArray();

            if (found.Length < 2)
            {
                return false;
            }

            files = found;
            return true;
        }

        private static bool IsSegaCdPlatformHint(string platformHint)
        {
            if (string.IsNullOrWhiteSpace(platformHint))
            {
                return false;
            }

            return platformHint.Equals("segacd", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("sega cd", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("mega-cd", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("mega cd", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryFindAmigaCd32BiosPair(string resolvedBiosPath, out string mainKickstart, out string extKickstart)
        {
            mainKickstart = string.Empty;
            extKickstart = string.Empty;

            if (string.IsNullOrWhiteSpace(resolvedBiosPath))
            {
                return false;
            }

            var resolvedName = Path.GetFileName(resolvedBiosPath);
            if (!resolvedName.Equals("kick40060.CD32", StringComparison.OrdinalIgnoreCase) &&
                !resolvedName.Equals("kick40060.CD32.ext", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var dir = Path.GetDirectoryName(resolvedBiosPath);
            if (string.IsNullOrWhiteSpace(dir))
            {
                return false;
            }

            var mainCandidate = Path.Combine(dir, "kick40060.CD32");
            var extCandidate = Path.Combine(dir, "kick40060.CD32.ext");
            if (!File.Exists(mainCandidate) || !File.Exists(extCandidate))
            {
                return false;
            }

            mainKickstart = mainCandidate;
            extKickstart = extCandidate;
            return true;
        }

        private static MemoryStream BuildBiosZipBundleStream(params (string FilePath, string EntryName)[] files)
        {
            var bundleStream = new MemoryStream();
            try
            {
                using (var archive = new ZipArchive(bundleStream, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var (filePath, entryName) in files)
                    {
                        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
                        using var entryStream = entry.Open();
                        using var sourceStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        sourceStream.CopyTo(entryStream);
                    }
                }

                bundleStream.Position = 0;
                return bundleStream;
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to build BIOS zip bundle stream");
                bundleStream.Dispose();
                throw;
            }
        }

        private string ResolveBiosFilePath(string emulatorJsCore, string romFileName, string romPath, Platform series, string platformHint = null)
        {
            var effectivePlatformHint = !string.IsNullOrWhiteSpace(platformHint)
                ? platformHint
                : (series?.TitleSlug ?? series?.Title);
            var candidates = GetPreferredBiosFileNames(emulatorJsCore, romFileName, effectivePlatformHint);
            if (candidates.Count == 0)
            {
                return string.Empty;
            }

            var searchDirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(series?.Path))
            {
                searchDirs.Add(Path.Combine(series.Path, "BIOS"));
            }

            if (!string.IsNullOrWhiteSpace(romPath))
            {
                var romDir = Path.GetDirectoryName(romPath);
                if (!string.IsNullOrWhiteSpace(romDir))
                {
                    searchDirs.Add(Path.Combine(romDir, "BIOS"));
                    var parentDir = Path.GetDirectoryName(romDir);
                    if (!string.IsNullOrWhiteSpace(parentDir))
                    {
                        searchDirs.Add(Path.Combine(parentDir, "BIOS"));
                    }
                }
            }

            if (_appFolderInfo != null && !string.IsNullOrWhiteSpace(_appFolderInfo.AppDataFolder))
            {
                searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios"));
                if (!string.IsNullOrWhiteSpace(series?.TitleSlug))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", series.TitleSlug));
                }

                if (candidates.Contains("disksys.rom", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "fds"));
                }

                if (candidates.Contains("64DD_IPL.bin", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "64dd"));
                }

                if (candidates.Contains("jagcd.rom", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "jaguarcd"));
                }

                if (candidates.Contains("BS-X.bin", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "satellaview"));
                }

                if (candidates.Contains("STBIOS.bin", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "sufamiturbo"));
                }

                if (candidates.Contains("neocd_z.rom", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "neogeocd"));
                }

                if (candidates.Contains("pcfx.rom", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "pcfx"));
                }

                if (candidates.Contains("cdimono1.zip", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "cdi"));
                }

                if (candidates.Contains("kick40060.CD32", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "cd32"));
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "amiga"));
                }

                if (candidates.Contains("exec.bin", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "intellivision"));
                }

                if (candidates.Contains("bios7.bin", StringComparer.OrdinalIgnoreCase))
                {
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "nds"));
                    searchDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", "dsiware"));
                }
            }

            foreach (var dir in searchDirs.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(dir))
                {
                    continue;
                }

                foreach (var fileName in candidates)
                {
                    var fullPath = Path.Combine(dir, fileName);
                    if (File.Exists(fullPath))
                    {
                        return fullPath;
                    }
                }
            }

            return string.Empty;
        }

        private static List<string> GetPreferredBiosFileNames(string emulatorJsCore, string romFileName, string platformHint = null)
        {
            if (string.IsNullOrWhiteSpace(emulatorJsCore))
            {
                return new List<string>();
            }

            if (emulatorJsCore.Equals("segaCD", StringComparison.OrdinalIgnoreCase) ||
                ((emulatorJsCore.Equals("genesis_plus_gx", StringComparison.OrdinalIgnoreCase) ||
                  emulatorJsCore.Equals("genesis_plus_gx_wide", StringComparison.OrdinalIgnoreCase) ||
                  emulatorJsCore.Equals("picodrive", StringComparison.OrdinalIgnoreCase)) &&
                 IsSegaCdPlatformHint(platformHint)))
            {
                var name = romFileName ?? string.Empty;
                if (name.Contains("(Europe", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("(EUR", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("(PAL", StringComparison.OrdinalIgnoreCase))
                {
                    return new List<string> { "bios_CD_E.bin", "bios_CD_U.bin", "bios_CD_J.bin" };
                }

                if (name.Contains("(Japan", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("(JPN", StringComparison.OrdinalIgnoreCase))
                {
                    return new List<string> { "bios_CD_J.bin", "bios_CD_U.bin", "bios_CD_E.bin" };
                }

                return new List<string> { "bios_CD_U.bin", "bios_CD_E.bin", "bios_CD_J.bin" };
            }

            if (emulatorJsCore.Equals("psx", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("pcsx_rearmed", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("mednafen_psx_hw", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "scph5501.bin", "scph5500.bin", "scph5502.bin", "scph1001.bin", "PSXONPSP660.bin" };
            }

            if (emulatorJsCore.Equals("nds", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("melonds", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("desmume", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("desmume2015", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "nds_bios.zip", "bios7.bin", "bios9.bin", "firmware.bin", "dsi_bios7.bin", "dsi_bios9.bin", "dsi_firmware.bin", "dsi_nand.bin" };
            }

            if (emulatorJsCore.Equals("intv", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("freeintv", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "intellivision_bios.zip", "exec.bin", "grom.bin", "ecs.bin", "ivoice.bin" };
            }

            if (emulatorJsCore.Equals("segaSaturn", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "sega_101.bin", "mpr-17933.bin", "saturn_bios.bin" };
            }

            if (emulatorJsCore.Equals("gba", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "gba_bios.bin" };
            }

            if (emulatorJsCore.Equals("lynx", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "lynxboot.img" };
            }

            if (emulatorJsCore.Equals("pce", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("pcengine", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "syscard3.pce" };
            }

            if ((emulatorJsCore.Equals("nes", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("fceumm", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("nestopia", StringComparison.OrdinalIgnoreCase)) &&
                ((romFileName ?? string.Empty).EndsWith(".fds", StringComparison.OrdinalIgnoreCase) ||
                 IsFdsPlatformHint(platformHint)))
            {
                return new List<string> { "disksys.rom" };
            }

            if (emulatorJsCore.Equals("snes", StringComparison.OrdinalIgnoreCase) ||
                emulatorJsCore.Equals("bsnes", StringComparison.OrdinalIgnoreCase))
            {
                if ((romFileName ?? string.Empty).EndsWith(".bs", StringComparison.OrdinalIgnoreCase) ||
                    IsSatellaviewPlatformHint(platformHint))
                {
                    return new List<string> { "BS-X.bin" };
                }

                if ((romFileName ?? string.Empty).EndsWith(".st", StringComparison.OrdinalIgnoreCase) ||
                    IsSufamiTurboPlatformHint(platformHint))
                {
                    return new List<string> { "STBIOS.bin" };
                }
            }

            if ((emulatorJsCore.Equals("parallel_n64", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("n64", StringComparison.OrdinalIgnoreCase)) &&
                ((romFileName ?? string.Empty).EndsWith(".ndd", StringComparison.OrdinalIgnoreCase) ||
                 Is64ddPlatformHint(platformHint)))
            {
                return new List<string> { "64DD_IPL.bin", "IPL.n64" };
            }

            if (emulatorJsCore.Equals("atari5200", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "5200.rom" };
            }

            if (emulatorJsCore.Equals("coleco", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "colecovision.rom", "coleco.rom" };
            }

            if (emulatorJsCore.Equals("3do", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "panafz10.bin", "panafz1.bin", "goldstar.bin" };
            }

            if (emulatorJsCore.Equals("arcade", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "neogeo.zip" };
            }

            if (emulatorJsCore.Equals("neocd", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "neocd_z.rom", "neocdz.zip", "uni-bioscd.rom" };
            }

            if (emulatorJsCore.Equals("jaguarcd", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "jagcd.rom", "[BIOS] Atari Jaguar CD (World).j64" };
            }

            if (emulatorJsCore.Equals("pcfx", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "pcfx.rom", "pcfxbios.bin", "pcfx.bios" };
            }

            if (emulatorJsCore.Equals("same_cdi", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "cdimono1.zip", "cdimono2.zip", "cdibios.zip" };
            }

            if (emulatorJsCore.Equals("amiga", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { "amiga_cd32_bios.zip", "cd32_bios.zip", "kick40060.CD32", "kick40060.CD32.ext" };
            }

            return new List<string>();
        }

        private static bool IsSatellaviewPlatformHint(string platformHint)
        {
            if (string.IsNullOrWhiteSpace(platformHint))
            {
                return false;
            }

            return platformHint.Equals("satellaview", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("satellaview", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSufamiTurboPlatformHint(string platformHint)
        {
            if (string.IsNullOrWhiteSpace(platformHint))
            {
                return false;
            }

            return platformHint.Equals("sufamiturbo", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("sufami turbo", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFdsPlatformHint(string platformHint)
        {
            if (string.IsNullOrWhiteSpace(platformHint))
            {
                return false;
            }

            return platformHint.Equals("fds", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("famicom disk system", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("family computer disk system", StringComparison.OrdinalIgnoreCase);
        }

        private static bool Is64ddPlatformHint(string platformHint)
        {
            if (string.IsNullOrWhiteSpace(platformHint))
            {
                return false;
            }

            return platformHint.Equals("64dd", StringComparison.OrdinalIgnoreCase) ||
                   platformHint.Contains("64dd", StringComparison.OrdinalIgnoreCase);
        }

        private string ResolveRomFilePath(
            int romFileId,
            ref Platform series,
            ref int platformId,
            ref string safePlatform,
            ref string platformTitle)
        {
            try
            {
                var romFile = _mediaFileService.Get(romFileId);
                if (romFile == null)
                {
                    return string.Empty;
                }

                if (series == null && _seriesService != null && romFile.PlatformId > 0)
                {
                    try
                    {
                        series = _seriesService.GetSeries(romFile.PlatformId);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Trace(ex, "Unable to resolve platform {0} for ROM file path", romFile.PlatformId);
                        series = null;
                    }
                }

                if (series != null)
                {
                    if (platformId <= 0)
                    {
                        platformId = series.Id;
                    }

                    if (string.IsNullOrWhiteSpace(platformTitle))
                    {
                        platformTitle = series.Title ?? string.Empty;
                    }

                    if (string.IsNullOrWhiteSpace(safePlatform))
                    {
                        safePlatform = series.Title ?? series.TitleSlug ?? string.Empty;
                    }
                }

                if (!string.IsNullOrWhiteSpace(romFile.Path) && File.Exists(romFile.Path))
                {
                    return romFile.Path;
                }

                if (series != null && !string.IsNullOrWhiteSpace(series.Path) && !string.IsNullOrWhiteSpace(romFile.RelativePath))
                {
                    return Path.Combine(series.Path, romFile.RelativePath);
                }

                if (!string.IsNullOrWhiteSpace(romFile.Path))
                {
                    return romFile.Path;
                }

                return romFile.RelativePath ?? string.Empty;
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to resolve ROM file {0}", romFileId);
                return string.Empty;
            }
        }

        private static bool ShouldExtractZipForWebPlayer(string romPath, string emulatorJsCore)
        {
            if (string.IsNullOrWhiteSpace(romPath))
            {
                return false;
            }

            var ext = Path.GetExtension(romPath);
            if (!ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(emulatorJsCore) &&
                (emulatorJsCore.Equals("arcade", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("fbneo", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("mame2003_plus", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("neocd", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(emulatorJsCore) &&
                (emulatorJsCore.Equals("segaCD", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("genesis_plus_gx", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("genesis_plus_gx_wide", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("picodrive", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("psx", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("pcsx_rearmed", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("mednafen_psx_hw", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("psp", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("ppsspp", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("segaSaturn", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("3do", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("pce", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("pcengine", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("pcfx", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("amiga", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("same_cdi", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("jaguar", StringComparison.OrdinalIgnoreCase) ||
                 emulatorJsCore.Equals("jaguarcd", StringComparison.OrdinalIgnoreCase)) &&
                File.Exists(romPath))
            {
                try
                {
                    using var archive = ZipFile.OpenRead(romPath);
                    var fileEntries = archive.Entries.Where(e => !string.IsNullOrWhiteSpace(e.Name) && e.Length > 0).ToList();
                    if (fileEntries.Count > 1 ||
                        fileEntries.Any(e => Path.GetExtension(e.Name).Equals(".cue", StringComparison.OrdinalIgnoreCase)))
                    {
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    StaticLogger.Trace(ex, "Unable to inspect zip {0} for WebPlayer extraction", romPath);
                    return false;
                }
            }

            return true;
        }

        private static ZipArchiveEntry SelectBestRomZipEntry(ZipArchive archive)
        {
            var validEntries = archive.Entries
                .Where(e => !string.IsNullOrWhiteSpace(e.Name) && e.Length > 0)
                .ToList();

            if (validEntries.Count == 0)
            {
                return null;
            }

            foreach (var preferredExt in PreferredRomEntryExtensions)
            {
                var match = validEntries.FirstOrDefault(e =>
                    Path.GetExtension(e.Name).Equals(preferredExt, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    return match;
                }
            }

            var romExtMatch = validEntries.FirstOrDefault(e =>
            {
                var ext = Path.GetExtension(e.Name);
                return !string.IsNullOrWhiteSpace(ext) &&
                       !ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                       !ext.Equals(".7z", StringComparison.OrdinalIgnoreCase) &&
                       MediaFileExtensions.RomExtensions.Contains(ext);
            });

            return romExtMatch ?? validEntries.OrderByDescending(e => e.Length).FirstOrDefault();
        }

        private static string PeekZipRomEntryFileName(string zipPath)
        {
            try
            {
                using var archive = ZipFile.OpenRead(zipPath);
                var best = SelectBestRomZipEntry(archive);
                return best?.Name ?? string.Empty;
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to peek ROM zip entry in {0}", zipPath);
                return string.Empty;
            }
        }

        private static Stream TryOpenZipRomStream(string zipPath, out string innerFileName)
        {
            innerFileName = string.Empty;
            ZipArchive archive = null;
            try
            {
                archive = ZipFile.OpenRead(zipPath);
                var best = SelectBestRomZipEntry(archive);
                if (best == null)
                {
                    archive.Dispose();
                    return null;
                }

                var entryStream = best.Open();
                innerFileName = best.Name;
                return new ZipEntryStream(archive, entryStream, best.Length);
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to open ROM zip entry stream in {0}", zipPath);
                archive?.Dispose();
                return null;
            }
        }

        private sealed class ZipEntryStream : Stream
        {
            private readonly ZipArchive _archive;
            private readonly Stream _inner;
            private readonly long _length;
            private long _position;
            private bool _disposed;

            public ZipEntryStream(ZipArchive archive, Stream inner, long length)
            {
                _archive = archive;
                _inner = inner;
                _length = length;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => _length;

            public override long Position
            {
                get => _position;
                set => throw new NotSupportedException();
            }

            public override void Flush() => _inner.Flush();

            public override int Read(byte[] buffer, int offset, int count)
            {
                var read = _inner.Read(buffer, offset, count);
                _position += read;
                return read;
            }

            public override int Read(Span<byte> buffer)
            {
                var read = _inner.Read(buffer);
                _position += read;
                return read;
            }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                var read = await _inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);
                _position += read;
                return read;
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                var read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                _position += read;
                return read;
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if (!_disposed && disposing)
                {
                    _disposed = true;
                    _inner.Dispose();
                    _archive.Dispose();
                }

                base.Dispose(disposing);
            }

            public override async ValueTask DisposeAsync()
            {
                if (!_disposed)
                {
                    _disposed = true;
                    await _inner.DisposeAsync().ConfigureAwait(false);
                    _archive.Dispose();
                }

                await base.DisposeAsync().ConfigureAwait(false);
            }
        }

        private static PlatformCoreDef InferPlatformDefFromRomFile(string romPath)
        {
            var ext = Path.GetExtension(romPath);
            if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) && File.Exists(romPath))
            {
                var innerName = PeekZipRomEntryFileName(romPath);
                if (!string.IsNullOrWhiteSpace(innerName))
                {
                    ext = Path.GetExtension(innerName);
                }
            }

            if (string.IsNullOrWhiteSpace(ext))
            {
                return null;
            }

            return ext.ToLowerInvariant() switch
            {
                ".gb" => MatchPlatformDef("Game Boy"),
                ".gbc" => MatchPlatformDef("Game Boy Color"),
                ".gba" => MatchPlatformDef("Game Boy Advance"),
                ".nes" or ".unf" or ".fds" => MatchPlatformDef("NES"),
                ".sfc" or ".smc" or ".bs" or ".st" => MatchPlatformDef("SNES"),
                ".ndd" => MatchPlatformDef("Nintendo 64DD"),
                ".z64" or ".n64" or ".v64" => MatchPlatformDef("Nintendo 64"),
                ".nds" or ".dsi" => MatchPlatformDef("Nintendo DS"),
                ".3ds" or ".cci" or ".cia" => MatchPlatformDef("Nintendo 3DS"),
                ".md" or ".gen" or ".smd" => MatchPlatformDef("Genesis"),
                ".sms" => MatchPlatformDef("Master System"),
                ".sg" => MatchPlatformDef("SG-1000"),
                ".gg" => MatchPlatformDef("Game Gear"),
                ".32x" => MatchPlatformDef("Sega 32X"),
                ".pce" or ".sgx" => MatchPlatformDef("TurboGrafx-16"),
                ".vb" => MatchPlatformDef("Virtual Boy"),
                ".ws" or ".wsc" or ".pc2" => MatchPlatformDef("WonderSwan"),
                ".ngp" or ".ngc" => MatchPlatformDef("Neo Geo Pocket"),
                ".a26" => MatchPlatformDef("Atari 2600"),
                ".a52" => MatchPlatformDef("Atari 5200"),
                ".a78" => MatchPlatformDef("Atari 7800"),
                ".lnx" => MatchPlatformDef("Atari Lynx"),
                ".j64" or ".jag" => MatchPlatformDef("Atari Jaguar"),
                ".col" => MatchPlatformDef("ColecoVision"),
                ".cpr" => MatchPlatformDef("Amstrad GX4000"),
                ".int" => MatchPlatformDef("Intellivision"),
                ".pbp" => MatchPlatformDef("PlayStation"),
                ".cso" => MatchPlatformDef("PSP"),
                _ => null
            };
        }

        private static PlatformCoreDef MatchPlatformDef(string platformFolder)
        {
            if (string.IsNullOrWhiteSpace(platformFolder))
            {
                return null;
            }

            var trimmed = platformFolder.Trim();
            foreach (var def in PlatformDefs)
            {
                if (def.PlatformKey.Equals(trimmed, StringComparison.OrdinalIgnoreCase) ||
                    def.PlatformName.Equals(trimmed, StringComparison.OrdinalIgnoreCase) ||
                    def.Aliases.Any(a => a.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
                {
                    return def;
                }
            }

            PlatformCoreDef bestMatch = null;
            var bestAliasLength = 0;

            foreach (var def in PlatformDefs)
            {
                foreach (var alias in def.Aliases)
                {
                    if (alias.Length >= 3 &&
                        trimmed.Contains(alias, StringComparison.OrdinalIgnoreCase) &&
                        alias.Length > bestAliasLength)
                    {
                        bestMatch = def;
                        bestAliasLength = alias.Length;
                    }
                }
            }

            return bestMatch;
        }

        private string GetConfigFilePath()
        {
            if (_appFolderInfo == null || string.IsNullOrWhiteSpace(_appFolderInfo.AppDataFolder))
            {
                return null;
            }

            return Path.Combine(_appFolderInfo.AppDataFolder, "libretro_config.json");
        }

        private LibretroLauncherConfig LoadConfigInternal()
        {
            if (_inMemoryConfig != null)
            {
                return _inMemoryConfig;
            }

            try
            {
                var path = GetConfigFilePath();
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    var loaded = JsonSerializer.Deserialize<LibretroLauncherConfig>(json);
                    if (loaded != null)
                    {
                        loaded.CoreOverrides = loaded.CoreOverrides != null
                            ? new Dictionary<string, string>(loaded.CoreOverrides, StringComparer.OrdinalIgnoreCase)
                            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        _inMemoryConfig = loaded;
                        return _inMemoryConfig;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to read libretro_config.json");
            }

            _inMemoryConfig = new LibretroLauncherConfig();
            return _inMemoryConfig;
        }

        private void SaveConfigInternal(LibretroLauncherConfig config)
        {
            try
            {
                var path = GetConfigFilePath();
                if (string.IsNullOrWhiteSpace(path))
                {
                    return;
                }

                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to write libretro_config.json");
            }
        }
    }
}
