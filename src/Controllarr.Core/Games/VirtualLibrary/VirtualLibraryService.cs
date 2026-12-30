using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Games.VirtualLibrary
{
    public partial class VirtualLibraryService : IVirtualLibraryService, IHandle<PlatformRefreshCompleteEvent>, IHandleAsync<GameImportedEvent>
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
        private readonly IPlatformService _seriesService;
        private readonly Logger _logger;
        private readonly object _lock = new object();
        private readonly object _importDebounceLock = new object();
        private Timer _importDebounceTimer;

        public VirtualLibraryService(
            IAppFolderInfo appFolderInfo,
            IPlatformService seriesService,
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
                        if (profile.GroupMultiDiscFolders ||
                            PlatformCatalogService.IsDiscBasedPlatform(canonicalSlug, platform.Title))
                        {
                            M3uPlaylistHelper.EnsureM3uPlaylistsForDirectory(linkFullPath, recursive: true);
                        }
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

        public void SyncAllAutoOnImport()
        {
            var autoProfiles = GetAll().Where(p => p.AutoSyncOnImport).ToList();
            foreach (var profile in autoProfiles)
            {
                SyncVirtualLibrary(profile.Id);
            }
        }

        public void HandleAsync(GameImportedEvent message)
        {
            lock (_importDebounceLock)
            {
                if (_importDebounceTimer == null)
                {
                    _importDebounceTimer = new Timer(OnImportDebounceElapsed, null, 5000, Timeout.Infinite);
                }
                else
                {
                    _importDebounceTimer.Change(5000, Timeout.Infinite);
                }
            }
        }

        private void OnImportDebounceElapsed(object state)
        {
            try
            {
                SyncAllAutoOnImport();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Post-import virtual library auto-sync failed");
            }
        }

        public void Handle(PlatformRefreshCompleteEvent message)
        {
            SyncAllAuto();
        }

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
