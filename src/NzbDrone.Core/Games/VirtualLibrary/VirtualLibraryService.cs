using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Platforms.Events;

namespace NzbDrone.Core.Games.VirtualLibrary
{
    public partial class VirtualLibraryService : IVirtualLibraryService, IHandle<PlatformRefreshCompleteEvent>
    {
        private static readonly List<VirtualLibraryPresetInfo> Presets = new List<VirtualLibraryPresetInfo>
        {
            new VirtualLibraryPresetInfo
            {
                Key = "mister",
                Name = "MiSTer FPGA",
                Description = "Standard MiSTer FPGA network/SD layout under /games/{Core}/",
                ExampleLayout = "{Target}/games/NES, {Target}/games/SNES, {Target}/games/Genesis, {Target}/games/PSX"
            },
            new VirtualLibraryPresetInfo
            {
                Key = "retroarch",
                Name = "RetroArch / Libretro",
                Description = "Canonical Libretro database folder names for RetroArch playlist & directory scanning",
                ExampleLayout = "{Target}/Nintendo - Nintendo Entertainment System, {Target}/Sega - Mega Drive - Genesis"
            },
            new VirtualLibraryPresetInfo
            {
                Key = "analogue_pocket",
                Name = "Analogue Pocket (openFPGA)",
                Description = "Analogue Pocket openFPGA /Assets/{core}/common/ directory structure",
                ExampleLayout = "{Target}/Assets/nes/common, {Target}/Assets/snes/common, {Target}/Assets/genesis/common"
            },
            new VirtualLibraryPresetInfo
            {
                Key = "onionos",
                Name = "OnionOS / GarlicOS Handhelds",
                Description = "Miyoo Mini & RG35XX /Roms/{SystemCode}/ folder structure",
                ExampleLayout = "{Target}/Roms/FC, {Target}/Roms/SFC, {Target}/Roms/MD, {Target}/Roms/PS"
            },
            new VirtualLibraryPresetInfo
            {
                Key = "batocera",
                Name = "Batocera / Knulli / ES-DE (EmulationStation)",
                Description = "EmulationStation & Batocera /roms/{system}/ directory conventions",
                ExampleLayout = "{Target}/roms/nes, {Target}/roms/snes, {Target}/roms/megadrive, {Target}/roms/psx"
            },
            new VirtualLibraryPresetInfo
            {
                Key = "everdrive",
                Name = "Krikzz EverDrive / Flash Carts & ODEs",
                Description = "Clean root console directories for hardware flash carts and optical drive emulators",
                ExampleLayout = "{Target}/NES, {Target}/SNES, {Target}/MegaDrive, {Target}/N64, {Target}/GBA"
            }
        };

        private readonly IAppFolderInfo _appFolderInfo;
        private readonly ISeriesService _seriesService;
        private readonly Logger _logger;
        private readonly object _lock = new object();

        public VirtualLibraryService(
            IAppFolderInfo appFolderInfo,
            ISeriesService seriesService,
            Logger logger)
        {
            _appFolderInfo = appFolderInfo;
            _seriesService = seriesService;
            _logger = logger;
        }

        public List<VirtualLibraryPresetInfo> GetPresets()
        {
            return Presets;
        }

        public List<VirtualLibraryProfile> GetAll()
        {
            lock (_lock)
            {
                return LoadProfilesInternal();
            }
        }

        public VirtualLibraryProfile Save(VirtualLibraryProfile profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            lock (_lock)
            {
                var list = LoadProfilesInternal();
                if (profile.Id <= 0)
                {
                    profile.Id = list.Any() ? list.Max(p => p.Id) + 1 : 1;
                    list.Add(profile);
                }
                else
                {
                    var idx = list.FindIndex(p => p.Id == profile.Id);
                    if (idx >= 0)
                    {
                        list[idx] = profile;
                    }
                    else
                    {
                        list.Add(profile);
                    }
                }

                SaveProfilesInternal(list);
            }

            return SyncVirtualLibrary(profile.Id);
        }

        public void Delete(int id)
        {
            lock (_lock)
            {
                var list = LoadProfilesInternal();
                list.RemoveAll(p => p.Id == id);
                SaveProfilesInternal(list);
            }
        }

        public VirtualLibraryProfile SyncVirtualLibrary(int id)
        {
            VirtualLibraryProfile profile;
            lock (_lock)
            {
                var list = LoadProfilesInternal();
                profile = list.FirstOrDefault(p => p.Id == id);
                if (profile == null)
                {
                    return null;
                }
            }

            if (string.IsNullOrWhiteSpace(profile.TargetPath))
            {
                return profile;
            }

            try
            {
                Directory.CreateDirectory(profile.TargetPath);
                var allPlatforms = _seriesService?.GetAllSeries() ?? new List<Platform>();
                var linkedCount = 0;
                var expectedLinkPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var platform in allPlatforms)
                {
                    if (string.IsNullOrWhiteSpace(platform.Path) || !Directory.Exists(platform.Path))
                    {
                        continue;
                    }

                    var canonicalSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(
                        platform.TitleSlug,
                        platform.Title);

                    if (!IsPlatformSupportedByPreset(profile.HardwarePreset, canonicalSlug))
                    {
                        continue;
                    }

                    var relativeTargetFolder = MapPlatformToPresetRelativePath(
                        profile.HardwarePreset,
                        canonicalSlug,
                        platform.TitleSlug ?? platform.Title);

                    var linkFullPath = Path.GetFullPath(Path.Combine(profile.TargetPath, relativeTargetFolder));
                    expectedLinkPaths.Add(linkFullPath);

                    EnsureParentRealDirectories(profile.TargetPath, linkFullPath);

                    var parentDir = Path.GetDirectoryName(linkFullPath);
                    if (!string.IsNullOrWhiteSpace(parentDir))
                    {
                        Directory.CreateDirectory(parentDir);
                    }

                    if (TryCreateDirectorySymlinkOrJunction(linkFullPath, platform.Path))
                    {
                        linkedCount++;
                    }
                }

                PruneStaleSymlinks(profile.TargetPath, expectedLinkPaths);

                profile.LinkedConsoleCount = linkedCount;
                profile.LastSyncedAt = DateTime.UtcNow;
                profile.LastSyncMessage = $"Synced {linkedCount} console folder{(linkedCount == 1 ? string.Empty : "s")} via symlinks.";
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to sync Virtual Library '{0}' at {1}", profile.Name, profile.TargetPath);
                profile.LastSyncMessage = $"Sync error: {ex.Message}";
            }

            lock (_lock)
            {
                var list = LoadProfilesInternal();
                var idx = list.FindIndex(p => p.Id == profile.Id);
                if (idx >= 0)
                {
                    list[idx] = profile;
                    SaveProfilesInternal(list);
                }
            }

            return profile;
        }

        public void SyncAllAuto()
        {
            var autoProfiles = GetAll().Where(p => p.AutoSyncOnRefresh).ToList();
            foreach (var profile in autoProfiles)
            {
                SyncVirtualLibrary(profile.Id);
            }
        }

        public void Handle(PlatformRefreshCompleteEvent message)
        {
            SyncAllAuto();
        }

        private static readonly Dictionary<string, HashSet<string>> PresetPlatformRestrictions =
            new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["mister"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "nes", "fds", "snes", "satellaview", "sufamiturbo", "sgb", "n64", "64dd",
                    "gb", "gbc", "gba", "gameandwatch", "pokemonmini", "pokemini",
                    "sms", "gg", "gamegear", "sg1000", "genesis", "32x", "sega32x", "segacd", "saturn",
                    "ps1", "tg16", "tgcd", "supergrafx", "neogeo", "neogeocd",
                    "atari2600", "atari5200", "atari7800", "lynx", "jaguar", "jaguarcd",
                    "colecovision", "intellivision", "vectrex", "ws", "wonderswan", "wonderswancolor", "pcfx",
                    "supervision", "arduboy", "arcadia2001", "odyssey2", "videopacplus", "creativision", "vc4000", "cdi",
                    "cd32", "channelf", "scv", "pv1000", "gx4000", "studio2", "gamemaster", "adventurevision"
                },
                ["analogue_pocket"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "gb", "gbc", "gba", "ereader", "nes", "fds", "snes", "satellaview", "sufamiturbo",
                    "sms", "gg", "gamegear", "sg1000", "genesis",
                    "tg16", "supergrafx", "tgcd", "neogeo",
                    "atari2600", "atari5200", "atari7800", "lynx",
                    "ws", "wonderswan", "wonderswancolor", "pocketchallengev2", "ngp", "ngpc",
                    "colecovision", "intellivision", "supervision", "arduboy", "pokemini", "pokemonmini",
                    "virtualboy", "vb", "creativision", "arcadia2001", "odyssey2", "videopacplus", "channelf", "gameandwatch",
                    "studio2", "gamemaster", "adventurevision", "pv1000", "scv"
                },
                ["onionos"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "gb", "gbc", "gba", "ereader", "nes", "fds", "snes", "satellaview", "sufamiturbo", "sgb",
                    "sms", "gg", "gamegear", "sg1000", "genesis", "32x", "sega32x", "segacd", "pico",
                    "ps1", "tg16", "tgcd", "supergrafx", "neogeo", "neogeocd",
                    "atari2600", "atari5200", "atari7800", "lynx",
                    "colecovision", "intellivision", "vectrex",
                    "ws", "wonderswan", "wonderswancolor", "pocketchallengev2", "ngp", "ngpc",
                    "supervision", "arduboy", "gameandwatch",
                    "odyssey2", "videopacplus", "channelf", "pokemini", "pokemonmini", "virtualboy", "vb", "ds", "nds", "dsiware",
                    "scv", "gx4000", "arcadia2001", "creativision", "studio2", "vc4000", "pv1000", "gamemaster", "adventurevision"
                },
                ["everdrive"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "nes", "fds", "snes", "satellaview", "sufamiturbo", "sgb", "n64", "64dd",
                    "gb", "gbc", "gba", "ereader", "nds",
                    "sms", "gg", "gamegear", "sg1000", "genesis", "32x", "sega32x", "segacd", "pico",
                    "tg16", "tgcd", "supergrafx", "neogeo", "neogeocd",
                    "atari2600", "atari5200", "atari7800", "lynx", "jaguar", "jaguarcd", "colecovision", "intellivision",
                    "ws", "wonderswan", "wonderswancolor", "ngp", "ngpc", "channelf", "vectrex", "vb", "virtualboy",
                    "odyssey2", "videopacplus",
                    "ps1", "saturn", "dreamcast", "gamecube", "3do", "pcfx", "cd32", "cdi"
                }
            };

        private void EnsureParentRealDirectories(string targetRoot, string linkFullPath)
        {
            try
            {
                var rootFull = Path.GetFullPath(targetRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var current = Path.GetDirectoryName(linkFullPath);

                while (!string.IsNullOrWhiteSpace(current))
                {
                    var trimmed = current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(trimmed, rootFull, StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    if (Directory.Exists(trimmed))
                    {
                        var dirInfo = new DirectoryInfo(trimmed);
                        if (dirInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        {
                            Directory.Delete(trimmed);
                        }
                    }

                    current = Path.GetDirectoryName(trimmed);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed ensuring parent directories for {0}", linkFullPath);
            }
        }

        private void PruneStaleSymlinks(string targetRoot, HashSet<string> expectedLinkPaths)
        {
            try
            {
                if (!Directory.Exists(targetRoot))
                {
                    return;
                }

                PruneStaleSymlinksRecursive(targetRoot, expectedLinkPaths, isRoot: true);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed pruning stale symlinks in {0}", targetRoot);
            }
        }

        private void PruneStaleSymlinksRecursive(string dir, HashSet<string> expectedLinkPaths, bool isRoot)
        {
            foreach (var subDir in Directory.GetDirectories(dir))
            {
                var fullSubDir = Path.GetFullPath(subDir);
                var info = new DirectoryInfo(fullSubDir);
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (!expectedLinkPaths.Contains(fullSubDir))
                    {
                        Directory.Delete(fullSubDir);
                    }
                }
                else
                {
                    PruneStaleSymlinksRecursive(fullSubDir, expectedLinkPaths, isRoot: false);

                    if (!isRoot && !Directory.EnumerateFileSystemEntries(fullSubDir).Any())
                    {
                        Directory.Delete(fullSubDir);
                    }
                }
            }
        }

        private static readonly char[] UnsafeWindowsPathChars = new[] { '"', '%', '&', '|', '<', '>', '^', '!', ';', '\r', '\n', '\0' };

        internal static bool IsSafeWindowsJunctionPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
            {
                return false;
            }

            return path.IndexOfAny(UnsafeWindowsPathChars) < 0;
        }

        private bool TryCreateDirectorySymlinkOrJunction(string linkPath, string targetPath)
        {
            try
            {
                if (Directory.Exists(linkPath))
                {
                    var dirInfo = new DirectoryInfo(linkPath);
                    if (dirInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        Directory.Delete(linkPath);
                    }
                    else
                    {
                        return true;
                    }
                }

                Directory.CreateSymbolicLink(linkPath, targetPath);
                return true;
            }
            catch (Exception ex)
            {
                if (OsInfo.IsWindows)
                {
                    try
                    {
                        var fullLinkPath = Path.GetFullPath(linkPath);
                        var fullTargetPath = Path.GetFullPath(targetPath);

                        if (!IsSafeWindowsJunctionPath(fullLinkPath) || !IsSafeWindowsJunctionPath(fullTargetPath))
                        {
                            _logger.Warn("Blocked Windows junction creation with unsafe path characters: {0} -> {1}", linkPath, targetPath);
                            return false;
                        }

                        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{fullLinkPath}\" \"{fullTargetPath}\"")
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            RedirectStandardOutput = false,
                            RedirectStandardError = false
                        };

                        using (var proc = Process.Start(psi))
                        {
                            if (proc != null && proc.WaitForExit(3000) && proc.ExitCode == 0)
                            {
                                return true;
                            }
                        }
                    }
                    catch (Exception jEx)
                    {
                        _logger.Debug(jEx, "Windows junction fallback failed for {0}", linkPath);
                    }
                }

                _logger.Debug(ex, "Could not create symlink at {0} -> {1}", linkPath, targetPath);
                return false;
            }
        }

        private string GetStorageFilePath()
        {
            var appData = _appFolderInfo?.AppDataFolder ?? Path.GetTempPath();
            return Path.Combine(appData, "virtual_libraries.json");
        }

        private List<VirtualLibraryProfile> LoadProfilesInternal()
        {
            try
            {
                var path = GetStorageFilePath();
                if (!File.Exists(path))
                {
                    return new List<VirtualLibraryProfile>();
                }

                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<List<VirtualLibraryProfile>>(json) ?? new List<VirtualLibraryProfile>();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to read virtual_libraries.json");
                return new List<VirtualLibraryProfile>();
            }
        }

        private void SaveProfilesInternal(List<VirtualLibraryProfile> profiles)
        {
            try
            {
                var path = GetStorageFilePath();
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = JsonSerializer.Serialize(profiles, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to write virtual_libraries.json");
            }
        }
    }
}
