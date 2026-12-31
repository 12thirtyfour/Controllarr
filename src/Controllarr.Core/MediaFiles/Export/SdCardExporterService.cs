using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Extensions;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;

namespace Controllarr.Core.MediaFiles.Export
{
    public partial class SdCardExporterService : ISdCardExporterService
    {
        private static readonly IReadOnlyList<SdCardProfileDescriptor> ProfileCatalog = new List<SdCardProfileDescriptor>
        {
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.MiSTer,
                Name = "MiSTer FPGA",
                Category = "FPGA",
                PathTemplate = "games/{Core}/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = true,
                SupportsChdForOpticalDiscs = true,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.AnaloguePocket,
                Name = "Analogue Pocket (openFPGA)",
                Category = "FPGA",
                PathTemplate = "Assets/{Core}/common/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.RetroArch,
                Name = "RetroArch",
                Category = "Multi-System Frontend",
                PathTemplate = "downloads/{Platform}/{FileName}",
                UsesFat32AlphabeticalBuckets = false,
                SupportsZipPerRom = true,
                SupportsChdForOpticalDiscs = true,
                SupportsRvzForGameCubeWii = true
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.Batocera,
                Name = "Batocera / Knulli",
                Category = "Multi-System OS",
                PathTemplate = "roms/{SystemSlug}/{FileName}",
                UsesFat32AlphabeticalBuckets = false,
                SupportsZipPerRom = true,
                SupportsChdForOpticalDiscs = true,
                SupportsRvzForGameCubeWii = true
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.EmulationStation,
                Name = "EmulationStation DE (ES-DE / EmuDeck)",
                Category = "Multi-System Frontend",
                PathTemplate = "ROMs/{SystemSlug}/{FileName}",
                UsesFat32AlphabeticalBuckets = false,
                SupportsZipPerRom = true,
                SupportsChdForOpticalDiscs = true,
                SupportsRvzForGameCubeWii = true
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.OnionOS,
                Name = "OnionOS (Miyoo Mini / Plus)",
                Category = "Handheld CFW",
                PathTemplate = "Roms/{OnionSystem}/{FileName}",
                UsesFat32AlphabeticalBuckets = false,
                SupportsZipPerRom = true,
                SupportsChdForOpticalDiscs = true,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.GarlicOS,
                Name = "GarlicOS / MuOS (Anbernic RG35XX)",
                Category = "Handheld CFW",
                PathTemplate = "Roms/{OnionSystem}/{FileName}",
                UsesFat32AlphabeticalBuckets = false,
                SupportsZipPerRom = true,
                SupportsChdForOpticalDiscs = true,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.ArkOS,
                Name = "ArkOS / ROCKNIX / JELOS",
                Category = "Handheld CFW",
                PathTemplate = "roms/{SystemSlug}/{FileName}",
                UsesFat32AlphabeticalBuckets = false,
                SupportsZipPerRom = true,
                SupportsChdForOpticalDiscs = true,
                SupportsRvzForGameCubeWii = true
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.EverDrive,
                Name = "Krikzz EverDrive (N8 / GB / GBA / Mega EverDrive Pro / 64)",
                Category = "Flash Cart",
                PathTemplate = "{Platform}/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.FXPakPro,
                Name = "FXPak Pro / SD2SNES",
                Category = "Flash Cart",
                PathTemplate = "sd2snes/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.EZFlash,
                Name = "EZ-Flash (Omega / Definitive / Junior)",
                Category = "Flash Cart",
                PathTemplate = "ROMS/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.R4,
                Name = "R4 Wood / Flashcart",
                Category = "Flash Cart",
                PathTemplate = "Games/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.TwilightMenu,
                Name = "TWiLight Menu++ (DSi / 3DS)",
                Category = "Handheld CFW / Flash Cart",
                PathTemplate = "roms/nds/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.XStation,
                Name = "xStation (PlayStation 1 ODE)",
                Category = "Optical Drive Emulator (ODE)",
                PathTemplate = "00xstation/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.SwissGameCube,
                Name = "Swiss / GC Loader / Picoboot (GameCube)",
                Category = "Optical Drive Emulator (ODE)",
                PathTemplate = "games/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.Fenrir,
                Name = "Fenrir / Saroo / Satiator (Sega Saturn)",
                Category = "Optical Drive Emulator (ODE)",
                PathTemplate = "saturn/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            },
            new SdCardProfileDescriptor
            {
                Profile = SdCardDeviceProfile.GDEMU,
                Name = "GDEMU / MODE (Sega Dreamcast)",
                Category = "Optical Drive Emulator (ODE)",
                PathTemplate = "GDEMU/{AlphaBucket}/{FileName}",
                UsesFat32AlphabeticalBuckets = true,
                SupportsZipPerRom = false,
                SupportsChdForOpticalDiscs = false,
                SupportsRvzForGameCubeWii = false
            }
        };

        private static readonly HashSet<string> CartridgeRomExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".sfc", ".smc", ".nes", ".unf", ".fds", ".bs", ".st",
            ".gb", ".gbc", ".gba", ".raw",
            ".md", ".gen", ".smd", ".bin", ".sms", ".gg", ".sg", ".sf", ".sc", ".sf7",
            ".pce", ".sgx",
            ".a26", ".a52", ".a78", ".lnx", ".j64", ".jag",
            ".n64", ".z64", ".v64", ".ndd",
            ".nds", ".dsi", ".3ds", ".cia", ".cci",
            ".32x", ".neo", ".ngp", ".ngc", ".ws", ".wsc", ".vb",
            ".col", ".int", ".vec", ".min", ".o2", ".chf", ".st2", ".cpr",
            ".sv", ".tgc", ".fxe", ".gxb", ".hex", ".arduboy", ".pdx", ".p8", ".tic", ".pop", ".uze", ".wasm", ".mgw", ".pc2",
            ".rom", ".gam", ".wad"
        };

        private static readonly HashSet<string> RawOpticalDiscExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cue",
            ".iso",
            ".gdi",
            ".gcm"
        };

        public bool IsPlatformSupportedByProfile(SdCardDeviceProfile profile, string platformSlug, string platformTitle = null)
        {
            var deviceKey = profile switch
            {
                SdCardDeviceProfile.MiSTer => "mister",
                SdCardDeviceProfile.AnaloguePocket => "analogue_pocket",
                SdCardDeviceProfile.OnionOS => "onionos",
                SdCardDeviceProfile.GarlicOS => "garlicos",
                SdCardDeviceProfile.ArkOS => "arkos",
                SdCardDeviceProfile.EverDrive => "everdrive",
                SdCardDeviceProfile.TwilightMenu => "twilightmenu",
                SdCardDeviceProfile.FXPakPro => "fxpakpro",
                SdCardDeviceProfile.EZFlash => "ezflash",
                SdCardDeviceProfile.R4 => "r4",
                SdCardDeviceProfile.SwissGameCube => "swissgamecube",
                SdCardDeviceProfile.XStation => "xstation",
                SdCardDeviceProfile.Fenrir => "fenrir",
                SdCardDeviceProfile.GDEMU => "gdemu",
                _ => null
            };

            if (deviceKey == null)
            {
                return true;
            }

            var normalized = Parser.PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformTitle);
            return !string.IsNullOrWhiteSpace(normalized) &&
                   MetadataSource.Game.PlatformRegistry.Default.IsDeviceSupported(deviceKey, normalized);
        }

        private static readonly HashSet<string> OpticalDiscExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".chd", ".iso", ".cue", ".bin", ".gdi", ".cdi", ".m3u", ".cso", ".wbfs", ".rvz", ".wud", ".wux", ".wua", ".xiso", ".pbp"
        };

        private static readonly HashSet<string> OpticalDiscPlatforms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ps1", "ps2", "ps3", "psp", "playstation", "sony playstation", "playstation 2", "sony playstation 2",
            "playstation 3", "sony playstation 3", "playstation portable", "sony psp", "psx",
            "segacd", "sega cd", "mega cd", "mega-cd",
            "saturn", "sega saturn",
            "dreamcast", "sega dreamcast", "dc",
            "gamecube", "nintendo gamecube", "gcn", "ngc",
            "wii", "nintendo wii",
            "wiiu", "wii u", "nintendo wii u",
            "tgcd", "turbografx-cd", "pc engine cd", "pcecd",
            "jaguarcd", "jaguar cd", "atari jaguar cd",
            "xbox", "original xbox", "microsoft xbox", "xbox360", "xbox 360", "microsoft xbox 360",
            "3do", "neogeocd", "neo geo cd", "cdi", "cd-i", "philips cd-i",
            "pcfx", "pc-fx", "nec pc-fx", "cd32", "amiga cd32", "commodore amiga cd32"
        };

        public static bool IsDiscBasedGame(string platformFolder, string fileName, string gameTitle = null)
        {
            var ext = Path.GetExtension(fileName ?? string.Empty);
            if (OpticalDiscExtensions.Contains(ext))
            {
                return true;
            }

            var cleanPlatform = (platformFolder ?? string.Empty).Trim().ToLowerInvariant();
            if (OpticalDiscPlatforms.Contains(cleanPlatform) ||
                PlatformCatalogService.IsDiscBasedPlatform(cleanPlatform, cleanPlatform))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(gameTitle) &&
                Regex.IsMatch(gameTitle, @"\b(?:Disc|Disk|Track)\s*\d+", RegexOptions.IgnoreCase))
            {
                return true;
            }

            return false;
        }

        public static string ResolveDiscGameFolder(string gameTitle, string fileName)
        {
            var raw = !string.IsNullOrWhiteSpace(gameTitle)
                ? gameTitle.Trim()
                : Path.GetFileNameWithoutExtension(fileName);

            var stripped = Regex.Replace(raw, @"\s*\((?:Disc|Disk|Side)\s*[A-Z0-9]+[^\)]*\)", "", RegexOptions.IgnoreCase).Trim();
            return string.IsNullOrWhiteSpace(stripped) ? raw : stripped;
        }

        private static readonly Regex ExplicitRegionTagRegex = new Regex(
            @"\((?<tag>USA|Europe|Japan|World|Asia|Australia|Brazil|Canada|China|France|Germany|Italy|Korea|Mexico|Netherlands|Russia|Spain|Sweden|Taiwan|UK|United Kingdom|Unlicensed|Homebrew|Aftermarket|ROM Hacks|Hack|Translation)\b[^)]*\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public string BuildDeviceSaveRelativePath(SdCardDeviceProfile profile, string platformFolder, string gameTitle, string targetSaveFileName)
        {
            var safeFileName = Path.GetFileName(targetSaveFileName ?? string.Empty);
            if (safeFileName.IsNullOrWhiteSpace())
            {
                return string.Empty;
            }

            var safePlatform = string.IsNullOrWhiteSpace(platformFolder) ? "Unknown" : platformFolder.Trim();
            switch (profile)
            {
                case SdCardDeviceProfile.MiSTer:
                    return Path.Combine("saves", ResolveMisterCore(safePlatform), safeFileName);
                case SdCardDeviceProfile.AnaloguePocket:
                    return Path.Combine("Saves", ResolveAnaloguePocketCore(safePlatform), "common", safeFileName);
                case SdCardDeviceProfile.OnionOS:
                case SdCardDeviceProfile.GarlicOS:
                    return Path.Combine("Saves", "CurrentProfile", "saves", ResolveOnionOsSystem(safePlatform), safeFileName);
                case SdCardDeviceProfile.Batocera:
                case SdCardDeviceProfile.EmulationStation:
                case SdCardDeviceProfile.ArkOS:
                    return Path.Combine("saves", ResolveEmulationStationSlug(safePlatform), safeFileName);
                case SdCardDeviceProfile.RetroArch:
                    return Path.Combine("saves", safePlatform, safeFileName);
                case SdCardDeviceProfile.EverDrive:
                    return Path.Combine(safePlatform, "SAVE", safeFileName);
                case SdCardDeviceProfile.FXPakPro:
                    return Path.Combine("sd2snes", "saves", safeFileName);
                case SdCardDeviceProfile.EZFlash:
                    return Path.Combine("SAVER", safeFileName);
                case SdCardDeviceProfile.R4:
                case SdCardDeviceProfile.TwilightMenu:
                    return Path.Combine("roms", "nds", "saves", safeFileName);
                case SdCardDeviceProfile.XStation:
                    return Path.Combine("saves", safeFileName);
                default:
                    return Path.Combine("saves", safePlatform, safeFileName);
            }
        }

        public bool ExportConvertedSave(
            SdCardDeviceProfile profile,
            string targetMountPath,
            string platformFolder,
            string platformSlug,
            string gameTitle,
            string sourceSavePath,
            bool overwrite,
            Saves.ISaveFileConverterService converter,
            SdCardExportResult result,
            HashSet<string> exportedTargets)
        {
            if (string.IsNullOrWhiteSpace(targetMountPath) ||
                string.IsNullOrWhiteSpace(sourceSavePath) ||
                converter == null ||
                result == null ||
                !File.Exists(sourceSavePath))
            {
                return false;
            }

            var targetRoot = Path.GetFullPath(targetMountPath);
            var normalizedTargetRoot = Path.TrimEndingDirectorySeparator(targetRoot) + Path.DirectorySeparatorChar;

            var saveBaseName = Path.GetFileNameWithoutExtension(sourceSavePath);
            var sourceBytes = File.ReadAllBytes(sourceSavePath);
            var conversion = converter.ConvertForDevice(
                sourceBytes,
                Path.GetFileName(sourceSavePath),
                platformSlug,
                profile);

            var targetFileName = saveBaseName + conversion.TargetExtension;
            var relativeDest = BuildDeviceSaveRelativePath(profile, platformFolder, gameTitle, targetFileName);
            if (string.IsNullOrWhiteSpace(relativeDest))
            {
                return false;
            }

            var destPath = Path.GetFullPath(Path.Combine(targetRoot, relativeDest));
            if (!destPath.StartsWith(normalizedTargetRoot, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (exportedTargets != null && !exportedTargets.Add(destPath))
            {
                return false;
            }

            if (!overwrite && File.Exists(destPath))
            {
                return false;
            }

            var destDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrWhiteSpace(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            File.WriteAllBytes(destPath, conversion.Data);
            result.ExportedSaveCount++;
            if (conversion.WasConverted)
            {
                result.ConvertedSaveCount++;
            }

            result.ExportedSavePaths.Add(destPath);
            return true;
        }

        public string BuildDeviceBiosRelativePath(SdCardDeviceProfile profile, string platformFolder, string biosFileName)
        {
            var safeFileName = Path.GetFileName(biosFileName ?? string.Empty);
            if (safeFileName.IsNullOrWhiteSpace())
            {
                return string.Empty;
            }

            var cleanPlatform = (platformFolder ?? string.Empty).Trim();

            switch (profile)
            {
                case SdCardDeviceProfile.MiSTer:
                {
                    var core = ResolveMisterCore(cleanPlatform);
                    return Path.Combine("games", core, safeFileName);
                }

                case SdCardDeviceProfile.AnaloguePocket:
                {
                    var core = ResolveAnaloguePocketCore(cleanPlatform);
                    return Path.Combine("Assets", core, "common", safeFileName);
                }

                case SdCardDeviceProfile.OnionOS:
                case SdCardDeviceProfile.GarlicOS:
                    return Path.Combine("BIOS", safeFileName);

                case SdCardDeviceProfile.RetroArch:
                    return Path.Combine("system", safeFileName);

                case SdCardDeviceProfile.Batocera:
                case SdCardDeviceProfile.EmulationStation:
                case SdCardDeviceProfile.ArkOS:
                    return Path.Combine("bios", safeFileName);

                case SdCardDeviceProfile.TwilightMenu:
                    return Path.Combine("_nds", "TWiLightMenu", "bios", safeFileName);

                case SdCardDeviceProfile.EverDrive:
                case SdCardDeviceProfile.FXPakPro:
                case SdCardDeviceProfile.EZFlash:
                case SdCardDeviceProfile.R4:
                case SdCardDeviceProfile.SwissGameCube:
                case SdCardDeviceProfile.XStation:
                case SdCardDeviceProfile.Fenrir:
                case SdCardDeviceProfile.GDEMU:
                {
                    var folder = SanitizeFolderName(cleanPlatform);
                    return string.IsNullOrWhiteSpace(folder)
                        ? Path.Combine("BIOS", safeFileName)
                        : Path.Combine(folder, safeFileName);
                }

                default:
                    return Path.Combine("BIOS", safeFileName);
            }
        }

        private static string ResolveRegionFolder(string regionFolder, string fileName)
        {
            if (regionFolder.IsNotNullOrWhiteSpace())
            {
                return SanitizeFolderName(regionFolder.Trim());
            }

            if (fileName.IsNullOrWhiteSpace())
            {
                return null;
            }

            var match = ExplicitRegionTagRegex.Match(fileName);
            if (!match.Success)
            {
                return null;
            }

            var tag = match.Groups["tag"].Value;
            if (tag.Equals("Translation", StringComparison.OrdinalIgnoreCase))
            {
                return "Translations";
            }

            if (tag.Equals("Hack", StringComparison.OrdinalIgnoreCase) ||
                tag.Equals("ROM Hacks", StringComparison.OrdinalIgnoreCase))
            {
                return "ROM Hacks";
            }

            if (tag.Equals("Aftermarket", StringComparison.OrdinalIgnoreCase) ||
                tag.Equals("Homebrew", StringComparison.OrdinalIgnoreCase))
            {
                return "Homebrew";
            }

            if (tag.Equals("Unlicensed", StringComparison.OrdinalIgnoreCase))
            {
                return "Unlicensed";
            }

            var regionNumber = RegionHelper.GetRegionNumber(tag);
            var regionName = RegionHelper.GetRegionName(regionNumber);
            return regionName.IsNotNullOrWhiteSpace() ? SanitizeFolderName(regionName) : null;
        }

        private static string SanitizeFolderName(string value)
        {
            var invalidChars = Path.GetInvalidFileNameChars();
            var cleaned = new string(value.Select(c => invalidChars.Contains(c) ? '_' : c).ToArray()).Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? "Unknown" : cleaned;
        }

        private static string CombineNonEmpty(params string[] parts)
        {
            var filtered = parts.Where(p => p.IsNotNullOrWhiteSpace()).ToArray();
            return Path.Combine(filtered);
        }

        public string BuildDeviceRelativePath(SdCardDeviceProfile profile, string platformFolder, string gameTitle, string fileName, string regionFolder = null)
        {
            var safePlatform = platformFolder.IsNotNullOrWhiteSpace() ? platformFolder.Trim() : "Unknown";
            var safeFileName = Path.GetFileName(fileName);
            var region = ResolveRegionFolder(regionFolder, safeFileName);
            var bucket = ResolveAlphabeticalBucket(gameTitle.IsNotNullOrWhiteSpace() ? gameTitle : safeFileName);

            var isDisc = IsDiscBasedGame(safePlatform, safeFileName, gameTitle);
            var gameFolder = isDisc ? ResolveDiscGameFolder(gameTitle, safeFileName) : null;
            var discLeaf = isDisc ? Path.Combine(gameFolder, safeFileName) : safeFileName;

            switch (profile)
            {
                case SdCardDeviceProfile.OnionOS:
                case SdCardDeviceProfile.GarlicOS:
                    var onionSystem = ResolveOnionOsSystem(safePlatform);
                    return CombineNonEmpty("Roms", onionSystem, region, discLeaf);

                case SdCardDeviceProfile.AnaloguePocket:
                    var pocketCore = ResolveAnaloguePocketCore(safePlatform);
                    return CombineNonEmpty("Assets", pocketCore, "common", region, bucket, discLeaf);

                case SdCardDeviceProfile.MiSTer:
                    var misterCore = ResolveMisterCore(safePlatform);
                    return CombineNonEmpty("games", misterCore, region, bucket, discLeaf);

                case SdCardDeviceProfile.RetroArch:
                    return CombineNonEmpty("downloads", safePlatform, region, discLeaf);

                case SdCardDeviceProfile.Batocera:
                case SdCardDeviceProfile.ArkOS:
                    var batoceraSlug = ResolveEmulationStationSlug(safePlatform);
                    return CombineNonEmpty("roms", batoceraSlug, region, discLeaf);

                case SdCardDeviceProfile.EmulationStation:
                    var esSlug = ResolveEmulationStationSlug(safePlatform);
                    return CombineNonEmpty("ROMs", esSlug, region, discLeaf);

                case SdCardDeviceProfile.EverDrive:
                    return CombineNonEmpty(safePlatform, region, bucket, discLeaf);

                case SdCardDeviceProfile.FXPakPro:
                    return CombineNonEmpty("sd2snes", region, bucket, discLeaf);

                case SdCardDeviceProfile.EZFlash:
                    return CombineNonEmpty("ROMS", region, bucket, discLeaf);

                case SdCardDeviceProfile.R4:
                    return CombineNonEmpty("Games", region, bucket, discLeaf);

                case SdCardDeviceProfile.TwilightMenu:
                    var twilightSlug = ResolveEmulationStationSlug(safePlatform, "nds");
                    return CombineNonEmpty("roms", twilightSlug, region, bucket, discLeaf);

                case SdCardDeviceProfile.SwissGameCube:
                    return CombineNonEmpty("games", region, bucket, ResolveDiscGameFolder(gameTitle, safeFileName), safeFileName);

                case SdCardDeviceProfile.XStation:
                    return CombineNonEmpty("00xstation", region, bucket, ResolveDiscGameFolder(gameTitle, safeFileName), safeFileName);

                case SdCardDeviceProfile.Fenrir:
                    return CombineNonEmpty("saturn", region, bucket, ResolveDiscGameFolder(gameTitle, safeFileName), safeFileName);

                case SdCardDeviceProfile.GDEMU:
                    return CombineNonEmpty("GDEMU", region, bucket, ResolveDiscGameFolder(gameTitle, safeFileName), safeFileName);

                default:
                    return CombineNonEmpty(safePlatform, region, discLeaf);
            }
        }

        public SdCardExportPlan ResolveExportPlan(
            SdCardDeviceProfile profile,
            string platformFolder,
            string gameTitle,
            string sourceFileName,
            bool optimizeFormatsForDevice = false,
            string innerRomExtensionHint = null,
            string regionFolder = null)
        {
            return ResolveExportPlan(
                profile,
                platformFolder,
                gameTitle,
                sourceFileName,
                optimizeFormatsForDevice,
                optimizeFormatsForDevice,
                innerRomExtensionHint,
                regionFolder);
        }

        public SdCardExportPlan ResolveExportPlan(
            SdCardDeviceProfile profile,
            string platformFolder,
            string gameTitle,
            string sourceFileName,
            bool useCartridgeCompression,
            bool useDiscCompression,
            string innerRomExtensionHint = null,
            string regionFolder = null)
        {
            var safeFileName = Path.GetFileName(sourceFileName);

            if (!useCartridgeCompression && !useDiscCompression)
            {
                return new SdCardExportPlan
                {
                    Transformation = SdCardFormatTransformation.CopyAsIs,
                    RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, safeFileName, regionFolder)
                };
            }

            var descriptor = ProfileCatalog.FirstOrDefault(p => p.Profile == profile);
            var ext = Path.GetExtension(safeFileName)?.ToLowerInvariant() ?? string.Empty;
            var safePlatform = platformFolder?.Trim() ?? string.Empty;

            if (descriptor != null)
            {
                // 1. Disc compression: compress raw disc if useDiscCompression && target supports CHD/RVZ
                if (useDiscCompression &&
                    descriptor.SupportsChdForOpticalDiscs &&
                    RawOpticalDiscExtensions.Contains(ext) &&
                    IsChdSupportedPlatform(safePlatform))
                {
                    var chdFileName = Path.ChangeExtension(safeFileName, ".chd");
                    return new SdCardExportPlan
                    {
                        Transformation = SdCardFormatTransformation.CompressDiscToChd,
                        RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, chdFileName, regionFolder)
                    };
                }

                if (useDiscCompression &&
                    descriptor.SupportsRvzForGameCubeWii &&
                    RawOpticalDiscExtensions.Contains(ext) &&
                    IsRvzSupportedPlatform(safePlatform))
                {
                    var rvzFileName = Path.ChangeExtension(safeFileName, ".rvz");
                    return new SdCardExportPlan
                    {
                        Transformation = SdCardFormatTransformation.CompressDiscToRvz,
                        RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, rvzFileName, regionFolder)
                    };
                }

                // 2. Disc decompression: convert .chd/.rvz when target does NOT support them OR user disabled disc compression
                if ((!descriptor.SupportsChdForOpticalDiscs || !useDiscCompression) && ext == ".chd")
                {
                    var cueFileName = Path.ChangeExtension(safeFileName, ".cue");
                    return new SdCardExportPlan
                    {
                        Transformation = SdCardFormatTransformation.ConvertChdToCueBin,
                        RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, cueFileName, regionFolder)
                    };
                }

                if ((!descriptor.SupportsRvzForGameCubeWii || !useDiscCompression) && ext == ".rvz")
                {
                    var isoFileName = Path.ChangeExtension(safeFileName, ".iso");
                    return new SdCardExportPlan
                    {
                        Transformation = SdCardFormatTransformation.ConvertRvzToIso,
                        RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, isoFileName, regionFolder)
                    };
                }

                // 3. Cartridge compression: zip raw cartridge ROM if useCartridgeCompression && target supports zip
                if (useCartridgeCompression &&
                    descriptor.SupportsZipPerRom &&
                    CartridgeRomExtensions.Contains(ext) &&
                    !IsChdSupportedPlatform(safePlatform) &&
                    !IsRvzSupportedPlatform(safePlatform))
                {
                    var zipFileName = Path.ChangeExtension(safeFileName, ".zip");
                    return new SdCardExportPlan
                    {
                        Transformation = SdCardFormatTransformation.ZipSingleRom,
                        RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, zipFileName, regionFolder)
                    };
                }

                // 4. Cartridge decompression: extract .zip if target does NOT support .zip OR user disabled cartridge compression
                if ((!descriptor.SupportsZipPerRom || !useCartridgeCompression) && ext == ".zip")
                {
                    var targetExt = innerRomExtensionHint.IsNotNullOrWhiteSpace()
                        ? (innerRomExtensionHint.StartsWith(".") ? innerRomExtensionHint : "." + innerRomExtensionHint)
                        : PlatformCatalogService.GetDefaultRawExtension(safePlatform);

                    var rawFileName = Path.ChangeExtension(safeFileName, targetExt);
                    return new SdCardExportPlan
                    {
                        Transformation = SdCardFormatTransformation.ExtractZipToRawRom,
                        RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, rawFileName, regionFolder)
                    };
                }
            }

            return new SdCardExportPlan
            {
                Transformation = SdCardFormatTransformation.CopyAsIs,
                RelativeDestinationPath = BuildDeviceRelativePath(profile, platformFolder, gameTitle, safeFileName, regionFolder)
            };
        }

        public SdCardExportResult ExportToSdCard(
            SdCardDeviceProfile profile,
            string targetMountPath,
            IEnumerable<SdCardExportItem> items,
            bool overwrite = false,
            bool optimizeFormatsForDevice = false)
        {
            return ExportToSdCard(
                profile,
                targetMountPath,
                items,
                overwrite,
                optimizeFormatsForDevice,
                optimizeFormatsForDevice);
        }

        public SdCardExportResult ExportToSdCard(
            SdCardDeviceProfile profile,
            string targetMountPath,
            IEnumerable<SdCardExportItem> items,
            bool overwrite,
            bool useCartridgeCompression,
            bool useDiscCompression)
        {
            if (targetMountPath.IsNullOrWhiteSpace())
            {
                throw new ArgumentException("Target mount path is required.", nameof(targetMountPath));
            }

            var result = new SdCardExportResult
            {
                Profile = profile,
                TargetMountPath = targetMountPath,
                OptimizeFormatsForDevice = useCartridgeCompression || useDiscCompression
            };

            if (items == null)
            {
                return result;
            }

            var seenDestinationPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in items.Where(i => i != null && i.SourceFilePath.IsNotNullOrWhiteSpace()))
            {
                var isBios = item.IsBios;
                if (!isBios && RegionHelper.IsBios(item.SourceFilePath, item.GameTitle))
                {
                    _logger.Debug("Skipping BIOS file during SD export: {0}", item.SourceFilePath);
                    continue;
                }

                if (!_diskProvider.FileExists(item.SourceFilePath))
                {
                    _logger.Warn("Skipping missing source ROM during SD export: {0}", item.SourceFilePath);
                    continue;
                }

                SdCardExportPlan plan;
                if (isBios)
                {
                    var biosFileName = !string.IsNullOrWhiteSpace(item.CanonicalBiosFileName)
                        ? item.CanonicalBiosFileName
                        : Path.GetFileName(item.SourceFilePath);

                    plan = new SdCardExportPlan
                    {
                        Transformation = SdCardFormatTransformation.CopyAsIs,
                        RelativeDestinationPath = BuildDeviceBiosRelativePath(profile, item.PlatformFolder, biosFileName)
                    };
                }
                else
                {
                    plan = ResolveExportPlan(
                        profile,
                        item.PlatformFolder,
                        item.GameTitle,
                        Path.GetFileName(item.SourceFilePath),
                        useCartridgeCompression,
                        useDiscCompression,
                        item.InnerRomExtensionHint,
                        item.RegionFolder);
                }

                var destinationPath = Path.Combine(targetMountPath, plan.RelativeDestinationPath);
                var destinationFolder = Path.GetDirectoryName(destinationPath);

                if (!seenDestinationPaths.Add(destinationPath))
                {
                    _logger.Debug("Skipping duplicate SD export destination path in current batch: {0}", destinationPath);
                    continue;
                }

                if (destinationFolder.IsNotNullOrWhiteSpace() && !_diskProvider.FolderExists(destinationFolder))
                {
                    _diskProvider.CreateFolder(destinationFolder);
                }

                var exported = ExecuteExportTransformation(
                    plan.Transformation,
                    item,
                    destinationPath,
                    destinationFolder,
                    overwrite,
                    out var finalOutputPath);

                if (exported)
                {
                    result.DestinationPaths.Add(finalOutputPath);
                    result.AppliedTransformations.Add(plan.Transformation);
                    result.ExportedCount++;

                    ExportPlatformMediaAndGamelist(destinationFolder, item, overwrite, result);
                }
            }

            var exportedDirs = result.DestinationPaths
                .Select(Path.GetDirectoryName)
                .Where(d => d.IsNotNullOrWhiteSpace())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var dir in exportedDirs)
            {
                foreach (var m3u in M3uPlaylistHelper.EnsureM3uPlaylistsForDirectory(dir))
                {
                    if (!result.ExportedMediaPaths.Contains(m3u, StringComparer.OrdinalIgnoreCase))
                    {
                        result.ExportedMediaPaths.Add(m3u);
                    }
                }

                var dirName = Path.GetFileName(dir);
                if (M3uPlaylistHelper.HasDiscSuffix(dirName))
                {
                    var parentDir = Path.GetDirectoryName(dir);
                    if (parentDir.IsNotNullOrWhiteSpace())
                    {
                        foreach (var m3u in M3uPlaylistHelper.EnsureM3uPlaylistsForDirectory(parentDir))
                        {
                            if (!result.ExportedMediaPaths.Contains(m3u, StringComparer.OrdinalIgnoreCase))
                            {
                                result.ExportedMediaPaths.Add(m3u);
                            }
                        }
                    }
                }
            }

            return result;
        }

        private void ExportPlatformMediaAndGamelist(
            string destinationFolder,
            SdCardExportItem item,
            bool overwrite,
            SdCardExportResult result)
        {
            if (item?.SourceFilePath == null)
            {
                return;
            }

            var romDir = Path.GetDirectoryName(item.SourceFilePath);
            if (romDir.IsNullOrWhiteSpace())
            {
                return;
            }

            var candidateSourceDirs = new List<string> { romDir };
            var parentDir = Path.GetDirectoryName(romDir);
            if (parentDir.IsNotNullOrWhiteSpace())
            {
                candidateSourceDirs.Add(parentDir);
            }

            var targetPlatformDir = AlphabeticalBuckets.Contains(Path.GetFileName(destinationFolder))
                ? Path.GetDirectoryName(destinationFolder)
                : destinationFolder;

            if (targetPlatformDir.IsNullOrWhiteSpace())
            {
                return;
            }

            foreach (var sourceDir in candidateSourceDirs)
            {
                foreach (var assetType in MediaAssetTypes)
                {
                    var sourceMediaFolder = Path.Combine(sourceDir, "media", assetType);
                    if (_diskProvider.FolderExists(sourceMediaFolder))
                    {
                        var files = _diskProvider.GetFiles(sourceMediaFolder, false);
                        if (files != null)
                        {
                            foreach (var file in files)
                            {
                                var fileName = Path.GetFileName(file);
                                var targetMediaFolder = Path.Combine(targetPlatformDir, "media", assetType);
                                var targetFilePath = Path.Combine(targetMediaFolder, fileName);

                                if (!result.ExportedMediaPaths.Any(p => p.Equals(targetFilePath, StringComparison.OrdinalIgnoreCase)))
                                {
                                    if (!overwrite && (_diskProvider.FileExists(targetFilePath) || File.Exists(targetFilePath)))
                                    {
                                        continue;
                                    }

                                    if (!_diskProvider.FolderExists(targetMediaFolder))
                                    {
                                        _diskProvider.CreateFolder(targetMediaFolder);
                                    }

                                    _diskProvider.CopyFile(file, targetFilePath, overwrite);
                                    result.ExportedMediaAssetCount++;
                                    result.ExportedMediaPaths.Add(targetFilePath);
                                }
                            }
                        }
                    }
                }

                var sourceGamelist = Path.Combine(sourceDir, "gamelist.xml");
                if (_diskProvider.FileExists(sourceGamelist))
                {
                    var targetGamelist = Path.Combine(targetPlatformDir, "gamelist.xml");
                    if (!result.ExportedMediaPaths.Any(p => p.Equals(targetGamelist, StringComparison.OrdinalIgnoreCase)))
                    {
                        if (overwrite || (!_diskProvider.FileExists(targetGamelist) && !File.Exists(targetGamelist)))
                        {
                            _diskProvider.CopyFile(sourceGamelist, targetGamelist, overwrite);
                            result.ExportedMediaPaths.Add(targetGamelist);
                        }
                    }
                }
            }
        }

        private bool ExecuteExportTransformation(
            SdCardFormatTransformation transformation,
            SdCardExportItem item,
            string destinationPath,
            string destinationFolder,
            bool overwrite,
            out string finalOutputPath)
        {
            finalOutputPath = destinationPath;

            if (transformation != SdCardFormatTransformation.ExtractZipToRawRom &&
                !overwrite &&
                (_diskProvider.FileExists(destinationPath) || File.Exists(destinationPath)))
            {
                _logger.Debug("Skipping existing SD export file (overwrite disabled): {0}", destinationPath);
                return false;
            }

            switch (transformation)
            {
                case SdCardFormatTransformation.CompressDiscToChd:
                case SdCardFormatTransformation.CompressDiscToRvz:
                    if (_discCompressionService != null)
                    {
                        return _discCompressionService.CompressDisc(
                            item.SourceFilePath,
                            item.PlatformFolder,
                            out finalOutputPath,
                            destinationPath);
                    }

                    _diskProvider.CopyFile(item.SourceFilePath, destinationPath, overwrite);
                    return true;

                case SdCardFormatTransformation.ConvertChdToCueBin:
                case SdCardFormatTransformation.ConvertRvzToIso:
                    if (_discCompressionService != null)
                    {
                        var baseName = Path.GetFileNameWithoutExtension(destinationPath);
                        return _discCompressionService.DecompressDisc(
                            item.SourceFilePath,
                            destinationFolder,
                            out finalOutputPath,
                            baseName);
                    }

                    _diskProvider.CopyFile(item.SourceFilePath, destinationPath, overwrite);
                    return true;

                case SdCardFormatTransformation.ZipSingleRom:
                    if (File.Exists(item.SourceFilePath))
                    {
                        if (File.Exists(destinationPath))
                        {
                            if (!overwrite)
                            {
                                _logger.Debug("Skipping existing SD export zip (overwrite disabled): {0}", destinationPath);
                                return false;
                            }

                            File.Delete(destinationPath);
                        }

                        using (var archive = ZipFile.Open(destinationPath, ZipArchiveMode.Create))
                        {
                            archive.CreateEntryFromFile(item.SourceFilePath, Path.GetFileName(item.SourceFilePath), CompressionLevel.Optimal);
                        }

                        return true;
                    }

                    _diskProvider.CopyFile(item.SourceFilePath, destinationPath, overwrite);
                    return true;

                case SdCardFormatTransformation.ExtractZipToRawRom:
                    if (File.Exists(item.SourceFilePath))
                    {
                        using (var archive = ZipFile.OpenRead(item.SourceFilePath))
                        {
                            var candidateEntries = archive.Entries
                                .Where(e => !string.IsNullOrEmpty(e.Name) &&
                                            !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name))
                                .ToList();

                            var romEntry = candidateEntries.FirstOrDefault(e =>
                                               MediaFileExtensions.RomExtensions.Contains(Path.GetExtension(e.Name)))
                                           ?? candidateEntries.FirstOrDefault();

                            if (romEntry != null)
                            {
                                var safeEntryName = Path.GetFileName(romEntry.Name);
                                if (!string.IsNullOrWhiteSpace(safeEntryName))
                                {
                                    var actualFileName = Path.Combine(destinationFolder ?? string.Empty, safeEntryName);
                                    if (!string.IsNullOrWhiteSpace(destinationFolder))
                                    {
                                        var normalizedDest = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationFolder)) + Path.DirectorySeparatorChar;
                                        var fullOutput = Path.GetFullPath(actualFileName);
                                        if (!fullOutput.StartsWith(normalizedDest, StringComparison.OrdinalIgnoreCase))
                                        {
                                            throw new InvalidOperationException($"Blocked unsafe archive entry extraction path: {romEntry.Name}");
                                        }
                                    }

                                    if (!overwrite && (_diskProvider.FileExists(actualFileName) || File.Exists(actualFileName)))
                                    {
                                        _logger.Debug("Skipping existing extracted SD export file (overwrite disabled): {0}", actualFileName);
                                        return false;
                                    }

                                    romEntry.ExtractToFile(actualFileName, overwrite);
                                    finalOutputPath = actualFileName;
                                    return true;
                                }
                            }
                        }
                    }

                    _diskProvider.CopyFile(item.SourceFilePath, destinationPath, overwrite);
                    return true;

                default:
                    _diskProvider.CopyFile(item.SourceFilePath, destinationPath, overwrite);
                    return true;
            }
        }

        private static string ResolveAlphabeticalBucket(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return "#";
            }

            var firstChar = char.ToUpperInvariant(title.Trim()[0]);
            if (!char.IsLetter(firstChar))
            {
                return "#";
            }

            if (firstChar >= 'A' && firstChar <= 'F')
            {
                return "A-F";
            }

            if (firstChar >= 'G' && firstChar <= 'M')
            {
                return "G-M";
            }

            if (firstChar >= 'N' && firstChar <= 'S')
            {
                return "N-S";
            }

            return "T-Z";
        }
    }
}
