using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.Parser;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        internal static string GetHtgdbSmdbUrl(string platformSlug)
        {
            return GetHtgdbSmdbUrls(platformSlug).FirstOrDefault();
        }

        internal static List<string> GetHtgdbSmdbUrls(string platformSlug)
        {
            var urls = new List<string>();
            if (string.IsNullOrWhiteSpace(platformSlug))
            {
                return urls;
            }

            const string baseUrl = "https://raw.githubusercontent.com/frederic-mahe/Hardware-Target-Game-Database/master/EverDrive%20Pack%20SMDBs/";

            switch (platformSlug.ToLowerInvariant())
            {
                case "nes":
                    urls.Add(baseUrl + "EverDrive%20N8%20%26%20PowerPak%20SMDB.txt");
                    urls.Add(baseUrl + "NES2.0%20SMDB.txt");
                    break;
                case "fds":
                    urls.Add(baseUrl + "Famicom%20Disk%20System%20SMDB.txt");
                    break;
                case "snes":
                case "satellaview":
                case "sufamiturbo":
                    urls.Add(baseUrl + "Super%20EverDrive%20%26%20SD2SNES%20SMDB.txt");
                    break;
                case "n64":
                case "64dd":
                    urls.Add(baseUrl + "EverDrive%2064%20%26%2064drive%20SMDB.txt");
                    break;
                case "gb":
                    urls.Add(baseUrl + "Game%20Boy%20SMDB.txt");
                    break;
                case "gbc":
                    urls.Add(baseUrl + "Game%20Boy%20Color%20SMDB.txt");
                    break;
                case "gba":
                    urls.Add(baseUrl + "EverDrive%20GBA%20SMDB.txt");
                    break;
                case "genesis":
                    urls.Add(baseUrl + "Mega%20EverDrive%20SMDB.txt");
                    urls.Add(baseUrl + "MegaSD%20SMDB.txt");
                    break;
                case "segacd":
                    urls.Add(baseUrl + "SegaCD.txt");
                    break;
                case "32x":
                    urls.Add(baseUrl + "Sega%2032X%20SMDB.txt");
                    break;
                case "sms":
                    urls.Add(baseUrl + "Master%20EverDrive%20SMDB.txt");
                    break;
                case "gg":
                    urls.Add(baseUrl + "EverDrive%20GG%20SMDB.txt");
                    break;
                case "tg16":
                case "supergrafx":
                    urls.Add(baseUrl + "Turbo%20EverDrive%20%26%20Super%20SD%20System%203%20SMDB.txt");
                    break;
                case "tgcd":
                    urls.Add(baseUrl + "PC%20Engine%20CD%20Redump%20Supplement.txt");
                    break;
                case "neogeo":
                    urls.Add(baseUrl + "Darksoft%20Neo%20Geo%20SMDB.txt");
                    urls.Add(baseUrl + "MiSTer%20Neo%20Geo%20Add-On.txt");
                    break;
                case "atari2600":
                    urls.Add(baseUrl + "Atari%202600%20SMDB.txt");
                    break;
                case "atari5200":
                    urls.Add(baseUrl + "Atari%205200%20SMDB.txt");
                    break;
                case "atari7800":
                    urls.Add(baseUrl + "Atari%207800%20SMDB.txt");
                    break;
                case "lynx":
                    urls.Add(baseUrl + "Atari%20Lynx%20SMDB.txt");
                    break;
                case "jaguar":
                    urls.Add(baseUrl + "Atari%20Jaguar%20SMDB.txt");
                    break;
                case "vb":
                    urls.Add(baseUrl + "Virtual%20Boy%20SMDB.txt");
                    break;
                case "ngp":
                case "ngpc":
                    urls.Add(baseUrl + "NGPC%20RetroHQ%20SMDB.txt");
                    break;
                case "ws":
                case "wonderswan":
                    urls.Add(baseUrl + "Wonderswan%20SMDB.txt");
                    break;
                case "sg1000":
                    urls.Add(baseUrl + "Sega%20SG-1000%20SMDB.txt");
                    break;
                case "supervision":
                    urls.Add(baseUrl + "Watara%20Supervision%20SMDB.txt");
                    break;
                case "colecovision":
                case "coleco":
                    urls.Add(baseUrl + "Colecovision%20SMDB.txt");
                    break;
                case "channelf":
                    urls.Add(baseUrl + "Fairchild%20Channel%20F%20SMDB.txt");
                    break;
                case "vectrex":
                    urls.Add(baseUrl + "Vectrex%20SMDB.txt");
                    break;
                case "dreamcast":
                    urls.Add(baseUrl + "Dreamcast%20Supplement.txt");
                    break;
                case "ps1":
                case "psx":
                    urls.Add(baseUrl + "PlayStation%20Redump%20Supplement.txt");
                    break;
                case "saturn":
                    urls.Add(baseUrl + "Saturn%20Redump%20Supplement.txt");
                    break;
            }

            return urls;
        }

        internal static bool ShouldSkipSmdbPath(string smdbPath)
        {
            if (string.IsNullOrWhiteSpace(smdbPath))
            {
                return false;
            }

            var normalizedSmdbPath = smdbPath.Replace('\\', '/');
            var pathSegments = normalizedSmdbPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var directorySegments = pathSegments.Take(Math.Max(0, pathSegments.Length - 1)).ToArray();
            var fileName = Path.GetFileName(normalizedSmdbPath);

            if (!string.IsNullOrWhiteSpace(fileName))
            {
                var ext = Path.GetExtension(fileName);
                if (ext.Equals(".spc", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".nsf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".nsfe", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".vgm", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".vgz", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".gbs", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".hes", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".psf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".gsf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".usf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".2sf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".rsn", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Contains("VGM Player", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (directorySegments.Any(s => s.Equals("SPC", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("4 SPC", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("NSF Music", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("VGM Music", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Music Player", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Soundtrack", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Chiptune", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("GBS", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("HES", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            // Skip EverDrive duplicate playlist / collection sets (Best-Of, Top 100, Franchise, Genre, etc.),
            // subfolder audio/asset packs (FMVDATA, AUDIO, DATA, MD+, MSU-1), BIOS/firmware, and non-native emulator/tool folders
            // Check directorySegments only so playable filenames such as "... + ST BIOS (ST) [h1].sfc" are never dropped.
            return directorySegments.Any(s => s.Contains("Game Series Collections", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Best-Of", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Top 100", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("FMVDATA", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("AUDIO", StringComparison.OrdinalIgnoreCase) ||
                                              s.Equals("DATA", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("BIOS", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Firmware", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Boot ROM", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("BootROM", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Boot Image", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("System ROM", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("System Firmware", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Game Boy Emulator", StringComparison.OrdinalIgnoreCase) ||
                                              s.Equals("Scripts", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Jaguar CD", StringComparison.OrdinalIgnoreCase) ||
                                              s.Equals("InsmEdit", StringComparison.OrdinalIgnoreCase));
        }

        internal static bool ShouldSkipSmdbPathForPlatform(string platformSlug, string smdbPath, string romName = null)
        {
            if (ShouldSkipSmdbPath(smdbPath))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(smdbPath))
            {
                return false;
            }

            var slug = (platformSlug ?? string.Empty).ToLowerInvariant();
            var normalizedPath = smdbPath?.Replace('\\', '/') ?? string.Empty;
            var segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var trimmedRom = romName?.Trim() ?? string.Empty;

            bool HasSegment(params string[] needles) =>
                segments.Any(s => needles.Any(n => s.Contains(n, StringComparison.OrdinalIgnoreCase)));

            bool HasExtension(params string[] exts) =>
                exts.Any(ext => normalizedPath.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ||
                                trimmedRom.EndsWith(ext, StringComparison.OrdinalIgnoreCase));

            switch (slug)
            {
                case "snes":
                    return HasSegment("Satellaview", "BS-X", "Sufami Turbo") || HasExtension(".bs", ".st");
                case "satellaview":
                    if (segments.Any(s => s.Equals("Sufami Turbo", StringComparison.OrdinalIgnoreCase)) || HasExtension(".st"))
                    {
                        return true;
                    }

                    return !(HasSegment("BS-X", "Satellaview") || HasExtension(".bs"));
                case "sufamiturbo":
                    if (segments.Any(s => s.Equals("Sufami Turbo", StringComparison.OrdinalIgnoreCase)) || HasExtension(".st"))
                    {
                        return false;
                    }

                    if (HasSegment("BS-X", "Satellaview") || HasExtension(".bs"))
                    {
                        return true;
                    }

                    return !HasSegment("Sufami Turbo");
                case "nes":
                    return HasSegment("Famicom Disk System", "FDS") || HasExtension(".fds");
                case "n64":
                    return HasSegment("64DD") || HasExtension(".ndd");
                case "64dd":
                    return !HasSegment("64DD");
                case "genesis":
                    return HasSegment("32X", "Sega CD", "Mega-CD", "Mega CD", "Master System", "SG-1000", "Game Gear") ||
                           HasExtension(".32x", ".sms", ".gg", ".sg");
                case "sms":
                    return HasSegment("SG-1000", "Game Gear") || HasExtension(".sg", ".gg");
                case "tg16":
                    return HasSegment("SuperGrafx", "PC Engine CD", "TurboGrafx-CD", "CD-ROM") ||
                           HasExtension(".sgx") ||
                           IsSuperGrafxEntry(romName, null, romName, smdbPath);
                case "supergrafx":
                    return !(HasSegment("SuperGrafx") || HasExtension(".sgx"));
                case "gba":
                    return HasSegment("Nintendo Game Boy", "Game Boy &", "Game Boy Color", "Virtual Console") ||
                           HasExtension(".gb", ".gbc");
                case "gb":
                    return HasSegment("GBC Only", "GBC with GB Compatibility", "Black Carts") ||
                           HasExtension(".gbc");
                case "gbc":
                    return HasSegment("GB with GBC", "3 GB ") || HasExtension(".gb");
                case "ngp":
                    if (HasExtension(".ngc"))
                    {
                        return true;
                    }

                    if (HasExtension(".ngp"))
                    {
                        return false;
                    }

                    return !HasSegment("3 NGP", "NGP -");
                case "ngpc":
                    if (HasExtension(".ngc"))
                    {
                        return false;
                    }

                    if (HasExtension(".ngp"))
                    {
                        return true;
                    }

                    return HasSegment("3 NGP", "NGP -");
                case "ws":
                    if (HasExtension(".wsc"))
                    {
                        return true;
                    }

                    if (HasExtension(".ws"))
                    {
                        return false;
                    }

                    return !segments.Skip(1).Any(s => s.Contains("WonderSwan", StringComparison.OrdinalIgnoreCase) &&
                                                       !s.Contains("Color", StringComparison.OrdinalIgnoreCase));
                case "wonderswan":
                    if (HasExtension(".wsc"))
                    {
                        return false;
                    }

                    if (HasExtension(".ws"))
                    {
                        return true;
                    }

                    return segments.Skip(1).Any(s => s.Contains("WonderSwan", StringComparison.OrdinalIgnoreCase) &&
                                                     !s.Contains("Color", StringComparison.OrdinalIgnoreCase));
                case "segacd":
                    // Sega CD 32X titles are intentionally kept as versions inside Sega CD
                    return false;
                default:
                    return false;
            }
        }

        private static bool IsTranslationSmdbSegment(string segment)
        {
            if (string.IsNullOrWhiteSpace(segment))
            {
                return false;
            }

            if (segment.Contains("Translation", StringComparison.OrdinalIgnoreCase) &&
                !segment.Contains("Hack", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return segment.Contains("T-En", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRomHackSmdbSegment(string segment)
        {
            if (string.IsNullOrWhiteSpace(segment))
            {
                return false;
            }

            return segment.Contains("Translation", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Hack", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Enhancement", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Color Hack", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Colorization", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("(Color)", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("[Color]", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("MSU-1", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("MD+", StringComparison.OrdinalIgnoreCase) ||
                   (segment.Contains("Patch", StringComparison.OrdinalIgnoreCase) &&
                    !segment.Contains("Unpatched", StringComparison.OrdinalIgnoreCase)) ||
                   segment.Contains("Fix", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool TryResolveMsuOrMdPlusFolderTitle(string smdbPath, out string resolvedTitle)
        {
            resolvedTitle = null;
            if (string.IsNullOrWhiteSpace(smdbPath))
            {
                return false;
            }

            var normalizedPath = smdbPath.Replace('\\', '/');
            var pathSegments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (pathSegments.Length < 3)
            {
                return false;
            }

            var directorySegments = pathSegments.Take(pathSegments.Length - 1).ToArray();
            var isMsu1 = false;
            var isMdPlus = false;
            for (var i = 0; i < directorySegments.Length - 1; i++)
            {
                if (directorySegments[i].Contains("MSU-1", StringComparison.OrdinalIgnoreCase))
                {
                    isMsu1 = true;
                }
                else if (directorySegments[i].Contains("MD+", StringComparison.OrdinalIgnoreCase))
                {
                    isMdPlus = true;
                }
            }

            if (!isMsu1 && !isMdPlus)
            {
                return false;
            }

            var parentFolder = directorySegments[^1].Trim();
            if (string.IsNullOrWhiteSpace(parentFolder) ||
                parentFolder.Equals("MSU-1", StringComparison.OrdinalIgnoreCase) ||
                parentFolder.Equals("MD+", StringComparison.OrdinalIgnoreCase) ||
                parentFolder.Equals("3 MegaSD MD+", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var cleaned = RomParser.CleanIndexPrefix(parentFolder);
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return false;
            }

            if (isMsu1 && !cleaned.Contains("MSU", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = $"{cleaned} (MSU-1)";
            }
            else if (isMdPlus && !cleaned.Contains("MD+", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = $"{cleaned} (MD+)";
            }

            resolvedTitle = cleaned;
            return true;
        }

        internal static bool IsRetailGameDemoInSmdb(string fileName)
        {
            return !string.IsNullOrWhiteSpace(fileName) &&
                   RegionHelper.IsDedicatedGameDemo(fileName) &&
                   !RegionHelper.IsHomebrewOrAftermarket(fileName) &&
                   !RegionHelper.IsUnlicensed(fileName);
        }

        private static string ClassifyHtgdbCategory(string[] pathSegments, string fileName = null)
        {
            var directorySegments = pathSegments.Take(Math.Max(0, pathSegments.Length - 1)).ToArray();

            if (pathSegments.Any(s => s.Contains("Tools & Service", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Tools & Test", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Service Test", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Test Carts", StringComparison.OrdinalIgnoreCase) ||
                                      s.Equals("Utilities", StringComparison.OrdinalIgnoreCase) ||
                                      s.Equals("Utility", StringComparison.OrdinalIgnoreCase) ||
                                      s.Equals("Diagnostics", StringComparison.OrdinalIgnoreCase)))
            {
                return "Utilities";
            }

            if (pathSegments.Any(IsTranslationSmdbSegment))
            {
                return "Translations";
            }

            if (pathSegments.Any(IsRomHackSmdbSegment))
            {
                return "ROM Hacks";
            }

            if (directorySegments.Any(s => s.Contains("Demos & Intros", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("Demos", StringComparison.OrdinalIgnoreCase)))
            {
                if (IsRetailGameDemoInSmdb(fileName))
                {
                    return "HTGDB";
                }

                return RegionHelper.IsAftermarket(fileName) ? "Aftermarket" : "Homebrew";
            }

            if (pathSegments.Any(s => s.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase)))
            {
                return "Aftermarket";
            }

            if (pathSegments.Any(s => s.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Atari ST Port", StringComparison.OrdinalIgnoreCase)))
            {
                return "Homebrew";
            }

            if (pathSegments.Any(s => s.Contains("Unlicensed", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Pirate", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Bootleg", StringComparison.OrdinalIgnoreCase)))
            {
                return "Unlicensed";
            }

            return "HTGDB";
        }

        private List<GameCatalogEntry> ParseHtgdbContent(
            PlatformCatalogEntry platform,
            string smdbContent,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lines = smdbContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var slug = (platform?.Slug ?? string.Empty).Trim().ToLowerInvariant();
            var isOpticalPlatform = PlatformRegistry.Default.IsOpticalRedump(slug);

            if (isOpticalPlatform)
            {
                var groups = new Dictionary<string, List<(string RawName, string FileName, string SmdbPath, string[] PathSegments, int TrackNum, string Sha256, string Sha1, string Md5, string Crc32, long Size)>>(StringComparer.OrdinalIgnoreCase);
                var groupOrder = new List<string>();

                foreach (var line in lines)
                {
                    var parts = line.Split('\t');
                    if (parts.Length < 2)
                    {
                        continue;
                    }

                    var sha256 = parts[0].Trim().ToLowerInvariant();
                    var smdbPath = parts[1].Trim();
                    var sha1 = parts.Length > 2 ? parts[2].Trim().ToLowerInvariant() : string.Empty;
                    var md5 = parts.Length > 3 ? parts[3].Trim().ToLowerInvariant() : string.Empty;
                    var crc32 = parts.Length > 4 ? parts[4].Trim().ToLowerInvariant() : string.Empty;
                    var size = parts.Length > 5 && long.TryParse(parts[5].Trim(), out var parsedSize) && parsedSize > 0 ? parsedSize : 0L;

                    var normalizedSmdbPath = smdbPath.Replace('\\', '/');
                    var pathSegments = normalizedSmdbPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    var fileName = Path.GetFileName(normalizedSmdbPath);
                    var fileExt = Path.GetExtension(fileName);

                    if (string.IsNullOrWhiteSpace(fileName) ||
                        ShouldSkipSmdbPathForPlatform(platform?.Slug, normalizedSmdbPath, fileName) ||
                        (!string.IsNullOrWhiteSpace(fileExt) &&
                         (NonRomOrAudioExtensions.Contains(fileExt) ||
                          fileExt.Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
                          fileExt.Equals(".gdi", StringComparison.OrdinalIgnoreCase) ||
                          fileExt.Equals(".ccd", StringComparison.OrdinalIgnoreCase) ||
                          fileExt.Equals(".mds", StringComparison.OrdinalIgnoreCase))) ||
                        RegionHelper.IsBios(fileName) ||
                        RegionHelper.IsBios(smdbPath))
                    {
                        continue;
                    }

                    var trackMatch = AnyTrackNumberRegex.Match(fileName);
                    var trackNum = trackMatch.Success && int.TryParse(trackMatch.Groups["num"].Value, out var parsedTrackNum)
                        ? parsedTrackNum
                        : 0;

                    var baseStem = StripKnownRomExtension(fileName);
                    var rawName = StripTrackTagRegex.Replace(baseStem, string.Empty).Trim();
                    rawName = RomParser.CleanIndexPrefix(rawName);
                    if (string.IsNullOrWhiteSpace(rawName) && pathSegments.Length >= 2)
                    {
                        rawName = RomParser.CleanIndexPrefix(pathSegments[^2].Trim());
                    }

                    if (string.IsNullOrWhiteSpace(rawName) ||
                        RegionHelper.IsBios(rawName) ||
                        !IsValidGameTitle(rawName))
                    {
                        continue;
                    }

                    var parentDirKey = pathSegments.Length >= 2
                        ? string.Join("/", pathSegments.Take(pathSegments.Length - 1))
                        : string.Empty;
                    var groupKey = $"{parentDirKey}|{rawName}";
                    if (!groups.TryGetValue(groupKey, out var groupList))
                    {
                        groupList = new List<(string, string, string, string[], int, string, string, string, string, long)>();
                        groups[groupKey] = groupList;
                        groupOrder.Add(groupKey);
                    }

                    groupList.Add((rawName, fileName, smdbPath, pathSegments, trackNum, sha256, sha1, md5, crc32, size));
                }

                foreach (var groupKey in groupOrder)
                {
                    var groupRows = groups[groupKey];
                    var selectedRows = new List<(string RawName, string FileName, string SmdbPath, string[] PathSegments, int TrackNum, string Sha256, string Sha1, string Md5, string Crc32, long Size)>();

                    var mergedRows = groupRows.Where(r => r.TrackNum == 0).ToList();
                    var trackRows = groupRows.Where(r => r.TrackNum >= 1).ToList();
                    selectedRows.AddRange(mergedRows);

                    if (trackRows.Count > 0)
                    {
                        if (slug is "tgcd" or "pcfx")
                        {
                            var track2 = trackRows.Where(r => r.TrackNum == 2).ToList();
                            if (track2.Count > 0)
                            {
                                selectedRows.AddRange(track2);
                            }
                            else
                            {
                                var track1 = trackRows.Where(r => r.TrackNum == 1).ToList();
                                selectedRows.AddRange(track1.Count > 0 ? track1 : new[] { trackRows.OrderBy(r => r.TrackNum).First() });
                            }
                        }
                        else if (slug == "dreamcast")
                        {
                            var dcTracks = trackRows.Where(r => r.TrackNum == 3 || r.TrackNum == 1).ToList();
                            selectedRows.AddRange(dcTracks.Count > 0 ? dcTracks : new[] { trackRows.OrderBy(r => r.TrackNum).First() });
                        }
                        else
                        {
                            var primaryTracks = trackRows.Where(r => r.TrackNum == 1 || r.TrackNum == 2).ToList();
                            selectedRows.AddRange(primaryTracks.Count > 0 ? primaryTracks : new[] { trackRows.OrderBy(r => r.TrackNum).First() });
                        }
                    }

                    foreach (var row in selectedRows)
                    {
                        if (!HasSeenHash(seenCacheHashes, row.Sha256, row.Sha1, row.Md5, row.Crc32))
                        {
                            RegisterHashes(seenCacheHashes, row.Sha256, row.Sha1, row.Md5, row.Crc32);
                            datEntries.Add(new DatEntry
                            {
                                GameName = row.RawName,
                                RomName = row.FileName,
                                SmdbPath = row.SmdbPath,
                                Size = row.Size,
                                Sha256 = row.Sha256,
                                Sha1 = row.Sha1,
                                Md5 = row.Md5,
                                Crc32 = row.Crc32
                            });
                        }
                    }

                    if (selectedRows.Count == 0)
                    {
                        continue;
                    }

                    var preferredRow = selectedRows.FirstOrDefault(r => r.TrackNum == 0);
                    if (string.IsNullOrWhiteSpace(preferredRow.RawName))
                    {
                        var preferredTrackNum = slug is "tgcd" or "pcfx" ? 2 : (slug == "dreamcast" ? 3 : 1);
                        preferredRow = selectedRows.FirstOrDefault(r => r.TrackNum == preferredTrackNum);
                    }

                    if (string.IsNullOrWhiteSpace(preferredRow.RawName))
                    {
                        preferredRow = selectedRows[0];
                    }

                    if (HasSeenHash(seenHashes, preferredRow.Sha256, preferredRow.Sha1, preferredRow.Md5, preferredRow.Crc32))
                    {
                        var preferredTrackNum = slug is "tgcd" or "pcfx" ? 2 : (slug == "dreamcast" ? 3 : 1);
                        var unseenFallback = groupRows
                            .Where(r => !HasSeenHash(seenHashes, r.Sha256, r.Sha1, r.Md5, r.Crc32))
                            .OrderBy(r => r.TrackNum == preferredTrackNum ? 0 : (r.TrackNum == 2 ? 1 : 2))
                            .ThenBy(r => r.TrackNum == 0 ? int.MaxValue : r.TrackNum)
                            .FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(unseenFallback.RawName))
                        {
                            preferredRow = unseenFallback;
                        }
                    }

                    if (HasSeenHash(seenHashes, preferredRow.Sha256, preferredRow.Sha1, preferredRow.Md5, preferredRow.Crc32) ||
                        !seenNames.Add(preferredRow.RawName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, preferredRow.Sha256, preferredRow.Sha1, preferredRow.Md5, preferredRow.Crc32);

                    var smdbDateInfo = ResolveReleaseDateInfo(releaseYearLookup, preferredRow.Crc32, preferredRow.RawName);
                    var year = smdbDateInfo?.Year ?? platform.ReleaseYear;
                    var releaseDate = smdbDateInfo?.ReleaseDate;
                    var smdbCategory = ClassifyHtgdbCategory(preferredRow.PathSegments, preferredRow.FileName);
                    var effectiveVerificationSource = string.IsNullOrWhiteSpace(preferredRow.SmdbPath)
                        ? smdbCategory
                        : $"{smdbCategory} | {preferredRow.SmdbPath}";
                    var entry = CreateCatalogEntryFromNoIntroName(platform, preferredRow.RawName, year, effectiveVerificationSource, customReleaseDate: releaseDate);
                    if (entry != null)
                    {
                        entry.ExpectedSha256 = preferredRow.Sha256;
                        entry.ExpectedSha1 = preferredRow.Sha1;
                        entry.ExpectedMd5 = preferredRow.Md5;
                        entry.ExpectedCrc32 = preferredRow.Crc32;
                        results.Add(entry);
                    }
                }
            }
            else
            {
                foreach (var line in lines)
                {
                    var parts = line.Split('\t');
                    if (parts.Length < 2)
                    {
                        continue;
                    }

                    var sha256 = parts[0].Trim().ToLowerInvariant();
                    var smdbPath = parts[1].Trim();
                    var sha1 = parts.Length > 2 ? parts[2].Trim().ToLowerInvariant() : string.Empty;
                    var md5 = parts.Length > 3 ? parts[3].Trim().ToLowerInvariant() : string.Empty;
                    var crc32 = parts.Length > 4 ? parts[4].Trim().ToLowerInvariant() : string.Empty;
                    var size = parts.Length > 5 && long.TryParse(parts[5].Trim(), out var parsedSize) && parsedSize > 0 ? parsedSize : 0L;

                    var normalizedSmdbPath = smdbPath.Replace('\\', '/');
                    var pathSegments = normalizedSmdbPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

                    var fileName = Path.GetFileName(normalizedSmdbPath);

                    if (ShouldSkipSmdbPathForPlatform(platform?.Slug, normalizedSmdbPath, fileName))
                    {
                        continue;
                    }

                    if (!TryNormalizeDatEntryTitle(
                        platform,
                        blockOrGameName: null,
                        romName: fileName,
                        smdbPath: smdbPath,
                        explicitRegion: null,
                        sourceLabel: null,
                        isHackOrHomebrewFeed: false,
                        allowProseOverride: false,
                        rejectSecondaryTracks: true,
                        appendEncryptedTag: false,
                        out var rawName,
                        allowBadDumpTags: true))
                    {
                        continue;
                    }

                    if (TryResolveMsuOrMdPlusFolderTitle(normalizedSmdbPath, out var folderTitle) &&
                        IsValidGameTitle(folderTitle, allowBadDumpTags: true))
                    {
                        rawName = folderTitle;
                    }

                    if (!HasSeenHash(seenCacheHashes, sha256, sha1, md5, crc32))
                    {
                        RegisterHashes(seenCacheHashes, sha256, sha1, md5, crc32);
                        datEntries.Add(new DatEntry
                        {
                            GameName = rawName,
                            RomName = fileName,
                            SmdbPath = smdbPath,
                            Size = size,
                            Sha256 = sha256,
                            Sha1 = sha1,
                            Md5 = md5,
                            Crc32 = crc32
                        });
                    }

                    if (HasSeenHash(seenHashes, sha256, sha1, md5, crc32) || !seenNames.Add(rawName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, sha256, sha1, md5, crc32);

                    var smdbDateInfo = ResolveReleaseDateInfo(releaseYearLookup, crc32, rawName);
                    var year = smdbDateInfo?.Year ?? platform.ReleaseYear;
                    var releaseDate = smdbDateInfo?.ReleaseDate;

                    var smdbCategory = ClassifyHtgdbCategory(pathSegments, fileName);
                    var effectiveVerificationSource = string.IsNullOrWhiteSpace(smdbPath) ? smdbCategory : $"{smdbCategory} | {smdbPath}";
                    var entry = CreateCatalogEntryFromNoIntroName(platform, rawName, year, effectiveVerificationSource, customReleaseDate: releaseDate, allowBadDumpTags: true);
                    if (entry != null)
                    {
                        entry.ExpectedSha256 = sha256;
                        entry.ExpectedSha1 = sha1;
                        entry.ExpectedMd5 = md5;
                        entry.ExpectedCrc32 = crc32;
                        results.Add(entry);
                    }
                }
            }

            if (datEntries.Count > 0 && _datCacheService != null)
            {
                try
                {
                    var catalogName = $"{platform.LibretroSystemName} (HTGDB)";
                    var existing = _datCacheService.GetAllDatFiles();
                    if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Category = "HTGDB",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Trace(ex, "Unable to cache remote HTGDB entries for {0}", platform?.Name);
                }
            }

            return results;
        }
    }
}
