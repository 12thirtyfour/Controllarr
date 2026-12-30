using System;
using System.Collections.Generic;
using System.IO;

namespace Controllarr.Core.Games.Launcher
{
    public class LibretroLauncherConfig
    {
        public bool EnableWebPlayer { get; set; } = true;
        public string PreferredLaunchMode { get; set; } = "web";
        public string RetroArchExecutablePath { get; set; } = string.Empty;
        public string LibretroCoresDirectory { get; set; } = string.Empty;
        public string RetroArchConfigPath { get; set; } = string.Empty;
        public string EmulatorJsDataPath { get; set; } = "https://cdn.emulatorjs.org/stable/data/";
        public string DefaultShader { get; set; } = "none";
        public bool AutoInjectBios { get; set; } = true;
        public bool PersistBatterySaves { get; set; } = true;
        public string SaveLocationMode { get; set; } = "alongside";
        public string SavesDirectory { get; set; } = string.Empty;
        public bool EnableRetroAchievementsInPlayer { get; set; } = true;
        public bool FullScreenOnLaunch { get; set; }
        public Dictionary<string, string> CoreOverrides { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public class LibretroPlatformCoreOption
    {
        public string PlatformKey { get; set; }
        public string PlatformName { get; set; }
        public string DefaultCore { get; set; }
        public string SelectedCore { get; set; }
        public List<string> AvailableCores { get; set; } = new List<string>();
        public bool SupportsWebAssembly { get; set; }
        public string EmulatorJsCoreName { get; set; }
    }

    public class GameLaunchDescriptor
    {
        public int GameId { get; set; }
        public int PlatformId { get; set; }
        public string GameTitle { get; set; } = string.Empty;
        public string PlatformTitle { get; set; } = string.Empty;
        public string PlatformFolder { get; set; } = string.Empty;
        public string RomPath { get; set; } = string.Empty;
        public string RomFileName { get; set; } = string.Empty;
        public bool HasRomFile { get; set; }
        public string LibretroCore { get; set; } = string.Empty;
        public string EmulatorJsCore { get; set; } = string.Empty;
        public bool SupportsWebAssembly { get; set; }
        public bool RequiresWebAssemblyThreads { get; set; }
        public bool RequiresWebGL2 { get; set; }
        public string WebAssemblyUnsupportedReason { get; set; } = string.Empty;
        public string PreferredLaunchMode { get; set; } = "web";
        public string Shader { get; set; } = "none";
        public string EmulatorJsDataPath { get; set; } = "https://cdn.emulatorjs.org/stable/data/";
        public string RomStreamUrl { get; set; } = string.Empty;
        public string BiosStreamUrl { get; set; } = string.Empty;
        public string DesktopProtocolUri { get; set; } = string.Empty;
        public string WebPlayerUrl { get; set; } = string.Empty;
    }

    public class DesktopLaunchResult
    {
        public bool Success { get; set; }
        public string LaunchedMode { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public GameLaunchDescriptor Descriptor { get; set; }
    }

    public interface IGameLauncherService
    {
        LibretroLauncherConfig GetConfig();
        LibretroLauncherConfig SaveConfig(LibretroLauncherConfig config);
        List<LibretroPlatformCoreOption> GetPlatformCoreOptions();
        string ResolveLibretroCore(string platformFolder);
        GameLaunchDescriptor BuildLaunchDescriptor(int gameId, string platformFolder = "", string romPath = "", int romFileId = 0);
        DesktopLaunchResult LaunchDesktopGame(int gameId, string platformFolder = "", string romPath = "", int romFileId = 0);
        Stream OpenRomStream(int gameId, out string fileName, string platformFolder = "", string romPath = "", int romFileId = 0);
        Stream OpenBiosStream(int gameId, out string fileName, string platformFolder = "", string romPath = "", int romFileId = 0);
    }
}
