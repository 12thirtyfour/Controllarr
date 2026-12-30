using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaCover;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        private Tuple<Platform, List<Platforms.Game>> BuildPlatformAndGames(
            PlatformCatalogEntry platform,
            Games.EncryptionPreference encryptionPreference = Games.EncryptionPreference.NotEncrypted)
        {
            var platformEntity = MapPlatformToEntity(platform);
            var games = new List<Platforms.Game>();

            var platformGames = new List<GameCatalogEntry>();
            var seenNames = new Dictionary<string, GameCatalogEntry>(StringComparer.OrdinalIgnoreCase);
            var seenIds = new Dictionary<int, GameCatalogEntry>();
            var seenCanonicalEntries = new Dictionary<string, GameCatalogEntry>(StringComparer.OrdinalIgnoreCase);
            var seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var entriesByHash = new Dictionary<string, GameCatalogEntry>(StringComparer.OrdinalIgnoreCase);

            void IndexEntryByHashes(GameCatalogEntry entry)
            {
                if (entry == null)
                {
                    return;
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedSha256))
                {
                    entriesByHash.TryAdd($"sha256:{entry.ExpectedSha256.Trim().ToLowerInvariant()}", entry);
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedSha1))
                {
                    entriesByHash.TryAdd($"sha1:{entry.ExpectedSha1.Trim().ToLowerInvariant()}", entry);
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedMd5))
                {
                    entriesByHash.TryAdd($"md5:{entry.ExpectedMd5.Trim().ToLowerInvariant()}", entry);
                }

                if (IsValidCrc32(entry.ExpectedCrc32))
                {
                    entriesByHash.TryAdd($"crc:{entry.ExpectedCrc32.Trim().ToLowerInvariant()}", entry);
                }
            }

            bool TryFindEntryByHash(GameCatalogEntry candidate, out GameCatalogEntry matched)
            {
                matched = null;
                if (candidate == null)
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(candidate.ExpectedSha256) &&
                    entriesByHash.TryGetValue($"sha256:{candidate.ExpectedSha256.Trim().ToLowerInvariant()}", out var match256) &&
                    HasMatchingHash(match256, candidate))
                {
                    matched = match256;
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(candidate.ExpectedSha1) &&
                    entriesByHash.TryGetValue($"sha1:{candidate.ExpectedSha1.Trim().ToLowerInvariant()}", out var match1) &&
                    HasMatchingHash(match1, candidate))
                {
                    matched = match1;
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(candidate.ExpectedMd5) &&
                    entriesByHash.TryGetValue($"md5:{candidate.ExpectedMd5.Trim().ToLowerInvariant()}", out var match5) &&
                    HasMatchingHash(match5, candidate))
                {
                    matched = match5;
                    return true;
                }

                if (IsValidCrc32(candidate.ExpectedCrc32) &&
                    entriesByHash.TryGetValue($"crc:{candidate.ExpectedCrc32.Trim().ToLowerInvariant()}", out var matchCrc) &&
                    HasMatchingHash(matchCrc, candidate))
                {
                    matched = matchCrc;
                    return true;
                }

                return false;
            }

            bool TryRegisterCrossReferencedGame(GameCatalogEntry candidate, bool skipOnCanonicalCollision = false)
            {
                if (candidate == null ||
                    !HasAnyHash(candidate) ||
                    candidate.RegionNumber == RegionBios ||
                    RegionHelper.IsBios(candidate.NoIntroName ?? candidate.Title, candidate.Title, null, candidate.VerificationSource))
                {
                    return false;
                }

                if (string.Equals(platform.Slug, "snes", StringComparison.OrdinalIgnoreCase) &&
                    (IsSatellaviewEntry(candidate.NoIntroName, candidate.Title, null, candidate.VerificationSource) ||
                     IsSufamiTurboEntry(candidate.NoIntroName, candidate.Title, null, candidate.VerificationSource)))
                {
                    return false;
                }

                if (string.Equals(platform.Slug, "tg16", StringComparison.OrdinalIgnoreCase) &&
                    IsSuperGrafxEntry(candidate.NoIntroName, candidate.Title, null, candidate.VerificationSource))
                {
                    return false;
                }

                var canonicalTitle = NormalizeCanonicalCrossRefTitle(candidate.BaseTitle ?? candidate.Title);
                var canonicalRev = NormalizeCanonicalRevisionForKey(candidate.RevisionTag);
                var canonicalKey = $"{candidate.RegionNumber}:{canonicalTitle}:{canonicalRev}";

                // If a more specific special category (Homebrew, Aftermarket, Unlicensed, ROM Hack) matches the exact hash of a previously
                // registered retail/generic entry (e.g. No-Intro Jaguar mixing homebrew into World), reclassify it out of retail
                // before seenIds/seenNames short-circuits identical titles.
                if ((candidate.RegionNumber == RegionAftermarketAndHomebrew ||
                     candidate.RegionNumber == RegionUnlicensed ||
                     candidate.RegionNumber == RegionRomHacks ||
                     candidate.RegionNumber == RegionTranslations ||
                     candidate.RegionNumber == RegionUtilities ||
                     candidate.RegionNumber == RegionBooksMagazinesAndSamplers) &&
                    TryFindEntryByHash(candidate, out var hashMatchedSpecial))
                {
                    if (hashMatchedSpecial.RegionNumber is RegionUsa or RegionOtherRegions or RegionEurope or RegionJapan)
                    {
                        hashMatchedSpecial.RegionNumber = candidate.RegionNumber;
                        hashMatchedSpecial.RegionName = candidate.RegionName;
                    }

                    MergeMissingHashes(hashMatchedSpecial, candidate, seenHashes);
                    IndexEntryByHashes(hashMatchedSpecial);
                    return false;
                }

                var candidateKeyName = candidate.NoIntroName ?? candidate.Title;
                if (seenNames.TryGetValue(candidateKeyName, out var existingByName))
                {
                    MergeMissingHashes(existingByName, candidate, seenHashes);
                    IndexEntryByHashes(existingByName);
                    return false;
                }

                if (seenIds.TryGetValue(candidate.CatalogId, out var existingById))
                {
                    var existingKeyName = existingById.NoIntroName ?? existingById.Title;
                    var isSameGame = string.Equals(existingKeyName, candidateKeyName, StringComparison.OrdinalIgnoreCase) ||
                                     (HasAnyHash(existingById) && HasAnyHash(candidate) && HasMatchingHash(existingById, candidate));
                    if (isSameGame)
                    {
                        MergeMissingHashes(existingById, candidate, seenHashes);
                        IndexEntryByHashes(existingById);
                        return false;
                    }

                    // Distinct game suffered a deterministic CatalogId hash collision; assign a deterministic collision-free fallback ID.
                    var attempt = 1;
                    int resolvedId;
                    do
                    {
                        resolvedId = ComputeCollisionFallbackGameId(platform.Slug, candidateKeyName, attempt++);
                    }
                    while (seenIds.ContainsKey(resolvedId) ||
                           (DynamicGames.TryGetValue(resolvedId, out var existingDyn) &&
                            existingDyn.PlatformCatalogId != platform.CatalogId));

                    candidate.CatalogId = resolvedId;
                }

                // Cross-reference verification hashes so identical ROM dumps with scrambled/alternate titles (e.g. "Action Replay Pro" vs "Pro Action Replay") do not double up,
                // while distinct ROMs with conflicting stronger hashes are never merged on a CRC32 collision alone.
                if (TryFindEntryByHash(candidate, out var hashMatched))
                {
                    var existingIsSmdb = IsSmdbOrHtgdbSource(hashMatched.VerificationSource);
                    var candidateIsSmdb = IsSmdbOrHtgdbSource(candidate.VerificationSource);

                    if ((!hashMatched.HasExplicitRegion && candidate.HasExplicitRegion) ||
                        (candidateIsSmdb &&
                         candidate.HasExplicitRegion &&
                         !existingIsSmdb &&
                         hashMatched.RegionNumber is RegionUsa or RegionEurope or RegionJapan or RegionOtherRegions))
                    {
                        hashMatched.RegionNumber = candidate.RegionNumber;
                        hashMatched.RegionName = candidate.RegionName;
                        hashMatched.HasExplicitRegion = true;
                    }

                    MergeMissingHashes(hashMatched, candidate, seenHashes);
                    IndexEntryByHashes(hashMatched);
                    return false;
                }

                if (seenCanonicalEntries.TryGetValue(canonicalKey, out var existingCanonical))
                {
                    var bothHaveHashes = HasAnyHash(existingCanonical) && HasAnyHash(candidate);
                    if (!bothHaveHashes ||
                        HasMatchingHash(existingCanonical, candidate) ||
                        ShouldMergeIdenticalRetailHeaderVariant(existingCanonical, candidate))
                    {
                        MergeMissingHashes(existingCanonical, candidate, seenHashes);
                        IndexEntryByHashes(existingCanonical);
                        RegisterHashes(seenHashes, candidate.ExpectedSha256, candidate.ExpectedSha1, candidate.ExpectedMd5, candidate.ExpectedCrc32);
                        if (!string.IsNullOrWhiteSpace(candidate.ExpectedSha256))
                        {
                            entriesByHash.TryAdd($"sha256:{candidate.ExpectedSha256.Trim().ToLowerInvariant()}", existingCanonical);
                        }

                        if (!string.IsNullOrWhiteSpace(candidate.ExpectedSha1))
                        {
                            entriesByHash.TryAdd($"sha1:{candidate.ExpectedSha1.Trim().ToLowerInvariant()}", existingCanonical);
                        }

                        if (!string.IsNullOrWhiteSpace(candidate.ExpectedMd5))
                        {
                            entriesByHash.TryAdd($"md5:{candidate.ExpectedMd5.Trim().ToLowerInvariant()}", existingCanonical);
                        }

                        if (IsValidCrc32(candidate.ExpectedCrc32))
                        {
                            entriesByHash.TryAdd($"crc:{candidate.ExpectedCrc32.Trim().ToLowerInvariant()}", existingCanonical);
                        }

                        return false;
                    }

                    if (skipOnCanonicalCollision)
                    {
                        return false;
                    }

                    DisambiguateCollidingEntries(existingCanonical, candidate, platformGames, canonicalTitle);
                    canonicalRev = NormalizeCanonicalRevisionForKey(candidate.RevisionTag);
                    canonicalKey = $"{candidate.RegionNumber}:{canonicalTitle}:{canonicalRev}";
                }

                seenCanonicalEntries.TryAdd(canonicalKey, candidate);
                seenIds.TryAdd(candidate.CatalogId, candidate);
                seenNames.TryAdd(candidateKeyName, candidate);

                RegisterHashes(seenHashes, candidate.ExpectedSha256, candidate.ExpectedSha1, candidate.ExpectedMd5, candidate.ExpectedCrc32);
                IndexEntryByHashes(candidate);

                return true;
            }

            var syncedGames = SyncOnlineCatalogForPlatform(
                platform,
                encryptionPreference);
            foreach (var synced in syncedGames)
            {
                if (TryRegisterCrossReferencedGame(synced))
                {
                    DynamicGames[synced.CatalogId] = synced;
                    platformGames.Add(synced);
                }
            }

            foreach (var dynamicGame in DynamicGames.Values.Where(g => g.PlatformCatalogId == platform.CatalogId).ToList())
            {
                if (TryRegisterCrossReferencedGame(dynamicGame))
                {
                    DynamicGames[dynamicGame.CatalogId] = dynamicGame;
                    platformGames.Add(dynamicGame);
                }
            }

            try
            {
                var cachedDatEntries = _datCacheService?.GetEntriesForPlatform(platform.Slug, platform.Name, platform.LibretroSystemName);
                if (string.Equals(platform.Slug, "satellaview", StringComparison.OrdinalIgnoreCase) && _datCacheService != null)
                {
                    var snesBsEntries = (_datCacheService.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System", "Nintendo - Super Nintendo Entertainment System")
                        ?? Enumerable.Empty<DatEntry>())
                        .Where(e => e != null && IsSatellaviewEntry(e.GameName, null, e.RomName, e.SmdbPath))
                        .ToList();

                    if (snesBsEntries.Count > 0)
                    {
                        cachedDatEntries = (cachedDatEntries ?? Enumerable.Empty<DatEntry>()).Concat(snesBsEntries).ToList();
                    }
                }

                if (cachedDatEntries != null)
                {
                    var releaseYearLookup = !string.IsNullOrWhiteSpace(platform.LibretroSystemName) && _httpClient != null
                        ? FetchReleaseYearLookup(Uri.EscapeDataString(platform.LibretroSystemName))
                        : null;
                    var datFileMap = _datCacheService?.GetAllDatFiles()?.ToDictionary(d => d.Id) ?? new Dictionary<int, DatFile>();
                    var hasAuthoritativeRetailCatalog =
                        syncedGames.Any(g => g.VerificationSource != null &&
                                             (g.VerificationSource.StartsWith("No-Intro", StringComparison.OrdinalIgnoreCase) ||
                                              g.VerificationSource.StartsWith("Redump", StringComparison.OrdinalIgnoreCase))) ||
                        cachedDatEntries.Any(e =>
                            e != null &&
                            datFileMap.TryGetValue(e.DatFileId, out var df) &&
                            ((df.Category != null &&
                              (df.Category.StartsWith("No-Intro", StringComparison.OrdinalIgnoreCase) ||
                               df.Category.StartsWith("Redump", StringComparison.OrdinalIgnoreCase))) ||
                             (df.Name != null &&
                              (df.Name.Contains("(No-Intro", StringComparison.OrdinalIgnoreCase) ||
                               df.Name.Contains("(Redump", StringComparison.OrdinalIgnoreCase)))));

                    var opticalGroupsWithPrimaryTrack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var rescuedOpticalGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var isOpticalPlatformSlug = PlatformRegistry.Default.IsOpticalRedump(platform.Slug);
                    foreach (var probeEntry in cachedDatEntries)
                    {
                        if (probeEntry == null || string.IsNullOrWhiteSpace(probeEntry.GameName) || string.IsNullOrWhiteSpace(probeEntry.RomName))
                        {
                            continue;
                        }

                        var probeIsOpticalDat = isOpticalPlatformSlug ||
                                                (datFileMap.TryGetValue(probeEntry.DatFileId, out var probeDf) &&
                                                 ((probeDf.Category?.StartsWith("Redump", StringComparison.OrdinalIgnoreCase) == true) ||
                                                  (probeDf.Name?.Contains("(Redump", StringComparison.OrdinalIgnoreCase) == true)));
                        if (!probeIsOpticalDat)
                        {
                            continue;
                        }

                        var probeFileName = Path.GetFileName(probeEntry.RomName.Replace('\\', '/'));
                        var probeExt = Path.GetExtension(probeFileName);
                        if (!string.IsNullOrWhiteSpace(probeExt) && NonRomOrAudioExtensions.Contains(probeExt))
                        {
                            continue;
                        }

                        if (!IsSecondaryDiscTrack(probeFileName))
                        {
                            opticalGroupsWithPrimaryTrack.Add($"{probeEntry.DatFileId}|{probeEntry.GameName}");
                        }
                    }

                    foreach (var datEntry in cachedDatEntries)
                    {
                        if (datEntry == null)
                        {
                            continue;
                        }

                        if (ShouldSkipSmdbPathForPlatform(platform.Slug, datEntry.SmdbPath, datEntry.RomName))
                        {
                            continue;
                        }

                        if (string.Equals(platform.Slug, "snes", StringComparison.OrdinalIgnoreCase) &&
                            (IsSatellaviewEntry(datEntry.GameName, null, datEntry.RomName, datEntry.SmdbPath) ||
                             IsSufamiTurboEntry(datEntry.GameName, null, datEntry.RomName, datEntry.SmdbPath)))
                        {
                            continue;
                        }

                        if (string.Equals(platform.Slug, "tg16", StringComparison.OrdinalIgnoreCase) &&
                            IsSuperGrafxEntry(datEntry.GameName, null, datEntry.RomName, datEntry.SmdbPath))
                        {
                            continue;
                        }

                        var entryNameForVcCheck = datEntry.GameName ?? datEntry.RomName ?? string.Empty;
                        var platformSlugLower = platform.Slug?.ToLowerInvariant();
                        if (platformSlugLower is "wiivc" or "wiiuvc" or "3dsvc")
                        {
                            var isGameTdbForPlatform = datFileMap.TryGetValue(datEntry.DatFileId, out var vcDatFile) &&
                                                       vcDatFile.Category != null &&
                                                       vcDatFile.Category.Contains("GameTDB", StringComparison.OrdinalIgnoreCase);
                            if (!isGameTdbForPlatform && !VirtualConsoleTagRegex.IsMatch(entryNameForVcCheck))
                            {
                                continue;
                            }
                        }
                        else if (platformSlugLower is "wiiware" or "wii" or "wiiu" or "wiiueshop" or "3ds" or "3dseshop" &&
                                 VirtualConsoleTagRegex.IsMatch(entryNameForVcCheck))
                        {
                            continue;
                        }

                        var isRetroAchievementsDat =
                            datFileMap.TryGetValue(datEntry.DatFileId, out var raDatFile) &&
                            (string.Equals(raDatFile.Category, "RetroAchievements", StringComparison.OrdinalIgnoreCase) ||
                             (raDatFile.Name?.Contains("(RetroAchievements)", StringComparison.OrdinalIgnoreCase) == true));

                        if (isRetroAchievementsDat &&
                            HasSeenHash(seenHashes, datEntry.Sha256, datEntry.Sha1, datEntry.Md5, datEntry.Crc32))
                        {
                            continue;
                        }

                        var isSupplementalCachedDat = isRetroAchievementsDat ||
                            (hasAuthoritativeRetailCatalog &&
                             datFileMap.TryGetValue(datEntry.DatFileId, out var cachedDatFile) &&
                             (string.Equals(cachedDatFile.Category, "TOSEC", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(cachedDatFile.Category, "Libretro DAT", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(cachedDatFile.Category, "MAME Software List", StringComparison.OrdinalIgnoreCase) ||
                              cachedDatFile.Name?.Contains("(TOSEC)", StringComparison.OrdinalIgnoreCase) == true ||
                              cachedDatFile.Name?.Contains("(Libretro DAT)", StringComparison.OrdinalIgnoreCase) == true ||
                              cachedDatFile.Name?.Contains("(MAME Software List)", StringComparison.OrdinalIgnoreCase) == true));

                        var isOpticalEntry = isOpticalPlatformSlug ||
                                             (datFileMap.TryGetValue(datEntry.DatFileId, out var opticalDf) &&
                                              ((opticalDf.Category?.StartsWith("Redump", StringComparison.OrdinalIgnoreCase) == true) ||
                                               (opticalDf.Name?.Contains("(Redump", StringComparison.OrdinalIgnoreCase) == true)));
                        var opticalGroupKey = isOpticalEntry && !string.IsNullOrWhiteSpace(datEntry.GameName)
                            ? $"{datEntry.DatFileId}|{datEntry.GameName}"
                            : null;
                        var datRomFileName = !string.IsNullOrWhiteSpace(datEntry.RomName)
                            ? Path.GetFileName(datEntry.RomName.Replace('\\', '/'))
                            : string.Empty;
                        var datRomExt = Path.GetExtension(datRomFileName);
                        var isRescuableSecondaryTrack = opticalGroupKey != null &&
                                                        !opticalGroupsWithPrimaryTrack.Contains(opticalGroupKey) &&
                                                        !rescuedOpticalGroups.Contains(opticalGroupKey) &&
                                                        (string.IsNullOrWhiteSpace(datRomExt) || !NonRomOrAudioExtensions.Contains(datRomExt)) &&
                                                        IsSecondaryDiscTrack(datRomFileName);

                        if (!TryNormalizeDatEntryTitle(
                            platform,
                            datEntry.GameName,
                            datEntry.RomName,
                            datEntry.SmdbPath,
                            datEntry.Region,
                            sourceLabel: null,
                            isHackOrHomebrewFeed: false,
                            allowProseOverride: true,
                            rejectSecondaryTracks: !isRescuableSecondaryTrack,
                            appendEncryptedTag: false,
                            out var rawName,
                            allowBadDumpTags: !string.IsNullOrWhiteSpace(datEntry.SmdbPath)))
                        {
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(datEntry.SmdbPath) &&
                            TryResolveMsuOrMdPlusFolderTitle(datEntry.SmdbPath, out var msuOrMdPlusTitle) &&
                            IsValidGameTitle(msuOrMdPlusTitle, allowBadDumpTags: true))
                        {
                            rawName = msuOrMdPlusTitle;
                        }

                        var effectiveCategory = "Cross-Referenced DAT / SMDB Catalog";
                        if (datFileMap.TryGetValue(datEntry.DatFileId, out var datFile))
                        {
                            effectiveCategory = !string.IsNullOrWhiteSpace(datFile.Category) ? datFile.Category : datFile.Name;
                        }

                        if (!string.IsNullOrWhiteSpace(datEntry.SmdbPath))
                        {
                            var smdbParts = datEntry.SmdbPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                            var smdbDirParts = smdbParts.Take(Math.Max(0, smdbParts.Length - 1)).ToArray();
                            var smdbFileName = smdbParts.Length > 0 ? smdbParts[^1] : (datEntry.RomName ?? datEntry.GameName);
                            if (smdbParts.Any(s => s.Contains("Tools & Service", StringComparison.OrdinalIgnoreCase) ||
                                                   s.Contains("Tools & Test", StringComparison.OrdinalIgnoreCase) ||
                                                   s.Contains("Service Test", StringComparison.OrdinalIgnoreCase) ||
                                                   s.Contains("Test Carts", StringComparison.OrdinalIgnoreCase) ||
                                                   s.Equals("Utilities", StringComparison.OrdinalIgnoreCase) ||
                                                   s.Equals("Utility", StringComparison.OrdinalIgnoreCase) ||
                                                   s.Equals("Diagnostics", StringComparison.OrdinalIgnoreCase)))
                            {
                                effectiveCategory = "Utilities";
                            }
                            else if (smdbParts.Any(IsTranslationSmdbSegment))
                            {
                                effectiveCategory = "Translations";
                            }
                            else if (smdbParts.Any(IsRomHackSmdbSegment))
                            {
                                effectiveCategory = "ROM Hacks";
                            }
                            else if (smdbDirParts.Any(s => s.Contains("Demos & Intros", StringComparison.OrdinalIgnoreCase) ||
                                                           s.Equals("Demos", StringComparison.OrdinalIgnoreCase)))
                            {
                                if (IsRetailGameDemoInSmdb(smdbFileName))
                                {
                                    effectiveCategory = "HTGDB";
                                }
                                else if (RegionHelper.IsAftermarket(smdbFileName))
                                {
                                    effectiveCategory = "Aftermarket";
                                }
                                else
                                {
                                    effectiveCategory = "Homebrew";
                                }
                            }
                            else if (smdbParts.Any(s => s.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase)))
                            {
                                effectiveCategory = "Aftermarket";
                            }
                            else if (smdbParts.Any(s => s.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                                                       s.Contains("Atari ST Port", StringComparison.OrdinalIgnoreCase)))
                            {
                                effectiveCategory = "Homebrew";
                            }
                            else if (smdbParts.Any(s => s.Contains("Unlicensed", StringComparison.OrdinalIgnoreCase) ||
                                                       s.Contains("Pirate", StringComparison.OrdinalIgnoreCase) ||
                                                       s.Contains("Bootleg", StringComparison.OrdinalIgnoreCase)))
                            {
                                effectiveCategory = "Unlicensed";
                            }
                        }

                        var isSpecialCategory = effectiveCategory == "Utilities" ||
                                                effectiveCategory == "Translations" ||
                                                effectiveCategory == "ROM Hacks" ||
                                                effectiveCategory == "Homebrew" ||
                                                effectiveCategory == "Aftermarket" ||
                                                effectiveCategory == "Aftermarket & Homebrew" ||
                                                effectiveCategory == "Unlicensed";

                        if (!isSpecialCategory &&
                            HasSeenHash(seenHashes, datEntry.Sha256, datEntry.Sha1, datEntry.Md5, datEntry.Crc32) &&
                            !HasUnseenHash(seenHashes, datEntry.Sha256, datEntry.Sha1, datEntry.Md5, datEntry.Crc32))
                        {
                            var probe = new GameCatalogEntry
                            {
                                ExpectedSha256 = datEntry.Sha256?.Trim().ToLowerInvariant(),
                                ExpectedSha1 = datEntry.Sha1?.Trim().ToLowerInvariant(),
                                ExpectedMd5 = datEntry.Md5?.Trim().ToLowerInvariant(),
                                ExpectedCrc32 = IsValidCrc32(datEntry.Crc32) ? datEntry.Crc32.Trim().ToLowerInvariant() : null
                            };

                            if (!TryFindEntryByHash(probe, out var existingHashEntry) ||
                                (existingHashEntry.HasExplicitRegion &&
                                 (!IsSmdbOrHtgdbSource(effectiveCategory) || IsSmdbOrHtgdbSource(existingHashEntry.VerificationSource))))
                            {
                                continue;
                            }
                        }

                        var cachedDateInfo = ResolveReleaseDateInfo(releaseYearLookup, datEntry.Crc32, rawName, datEntry.GameName);
                        var cachedYear = cachedDateInfo?.Year ?? platform.ReleaseYear;
                        var cachedReleaseDate = cachedDateInfo?.ReleaseDate;

                        var effectiveVerificationSource = string.IsNullOrWhiteSpace(datEntry.SmdbPath)
                            ? effectiveCategory
                            : $"{effectiveCategory} | {datEntry.SmdbPath}";

                        var converted = CreateCatalogEntryFromNoIntroName(platform, rawName, cachedYear, effectiveVerificationSource, customReleaseDate: cachedReleaseDate, explicitDatRegion: datEntry.Region, allowBadDumpTags: !string.IsNullOrWhiteSpace(datEntry.SmdbPath));
                        if (converted != null)
                        {
                            converted.ExpectedSha256 = datEntry.Sha256?.Trim().ToLowerInvariant();
                            converted.ExpectedSha1 = datEntry.Sha1?.Trim().ToLowerInvariant();
                            converted.ExpectedMd5 = datEntry.Md5?.Trim().ToLowerInvariant();
                            converted.ExpectedCrc32 = IsValidCrc32(datEntry.Crc32) ? datEntry.Crc32.Trim().ToLowerInvariant() : null;

                            if (TryRegisterCrossReferencedGame(converted, skipOnCanonicalCollision: isSupplementalCachedDat))
                            {
                                DynamicGames[converted.CatalogId] = converted;
                                platformGames.Add(converted);
                                if (isRescuableSecondaryTrack && opticalGroupKey != null)
                                {
                                    rescuedOpticalGroups.Add(opticalGroupKey);
                                }
                            }
                        }
                    }
                }

                InvalidatePlatformHashIndex(platform.CatalogId);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to cross-reference DAT entries for platform {0}", platform.Name);
            }

            DeduplicateCatalogEntriesByHash(platformGames);
            PairDlcWithBaseGames(platformGames);
            MarkLatestAndInitialRevisions(platformGames);

            var selectedGameIds = GetSelectedGameIdsForPlatform(platform.CatalogId);
            var hasExplicitSelection = selectedGameIds.Count > 0;
            var defaultMonitoredGameIds = GetDefaultMonitoredGameIds(platformGames, encryptionPreference);

            var gameCounters = new Dictionary<int, int>();
            var absoluteGameCounter = 0;

            foreach (var game in platformGames
                .Where(g => g.RegionNumber != RegionBios && !RegionHelper.IsBios(g.NoIntroName ?? g.Title, g.Title, null, g.VerificationSource))
                .OrderBy(g => StripArticle(g.BaseTitle ?? g.Title), StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => IsPreReleaseVersion(g.RevisionTag, g.NoIntroName) ? 2 : (IsEncryptedVersion(g.RevisionTag, g.NoIntroName) ? 1 : 0))
                .ThenBy(g => GetRevisionSortOrder(g.RevisionTag))
                .ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase))
            {
                var seasonNum = game.RegionNumber;
                gameCounters.TryGetValue(seasonNum, out var currentGameNum);
                currentGameNum++;
                gameCounters[seasonNum] = currentGameNum;
                game.GameNumber = currentGameNum;

                absoluteGameCounter++;
                game.AbsoluteGameNumber = absoluteGameCounter;

                var isUnofficial = seasonNum == RegionUnlicensed ||
                                   seasonNum == RegionAftermarketAndHomebrew ||
                                   seasonNum == RegionRomHacks ||
                                   seasonNum == RegionTranslations ||
                                   seasonNum == RegionUtilities ||
                                   seasonNum == RegionBooksMagazinesAndSamplers ||
                                   IsPreReleaseVersion(game.RevisionTag, game.NoIntroName);

                var isMonitored = hasExplicitSelection
                    ? selectedGameIds.Contains(game.CatalogId)
                    : !isUnofficial && defaultMonitoredGameIds.Contains(game.CatalogId);

                games.Add(CreateEpisodeForGame(game, 0, isMonitored));
            }

            var presentRegionNumbers = games.Select(e => e.RegionNumber).Distinct().ToHashSet();
            platformEntity.Seasons = platformEntity.Seasons.Where(s => presentRegionNumbers.Contains(s.RegionNumber)).ToList();

            return new Tuple<Platform, List<Platforms.Game>>(platformEntity, games);
        }

        private Platform MapPlatformToEntity(PlatformCatalogEntry platform)
        {
            var regions = BuildDefaultRegions();
            var firstReleased = new DateTime(platform.ReleaseYear, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var consoleImageUrl = GetConsoleImageUrl(platform);
            var images = new List<MediaCover.MediaCover>
            {
                new MediaCover.MediaCover(MediaCoverTypes.Poster, consoleImageUrl)
                {
                    Url = consoleImageUrl,
                    RemoteUrl = consoleImageUrl
                },
                new MediaCover.MediaCover(MediaCoverTypes.Banner, consoleImageUrl)
                {
                    Url = consoleImageUrl,
                    RemoteUrl = consoleImageUrl
                }
            };

            return new Platform
            {
                CatalogId = platform.CatalogId,
                Title = platform.Name,
                CleanTitle = platform.Name.CleanSeriesTitle(),
                SortTitle = SeriesTitleNormalizer.Normalize(platform.Name, platform.CatalogId),
                TitleSlug = platform.Slug,
                Overview = platform.Overview,
                Year = platform.ReleaseYear,
                FirstReleased = firstReleased,
                Status = SeriesStatusType.Continuing,
                SeriesType = SeriesTypes.Standard,
                Monitored = true,
                RegionFolder = true,
                PreferredArchiveFormat = "auto",
                OriginalLanguage = Language.English,
                Genres = new List<string> { "Platform", platform.Manufacturer },
                Ratings = new Ratings { Votes = 500, Value = 9.5m },
                Seasons = regions,
                Images = images
            };
        }

        private Platform MapGameToLookupPlatform(GameCatalogEntry game)
        {
            var regions = BuildDefaultRegions();
            foreach (var region in regions)
            {
                region.Monitored = region.RegionNumber == game.RegionNumber;
            }

            var displayTitle = $"{game.Title} [{game.PlatformShortName}]";
            var images = new List<MediaCover.MediaCover>();

            if (!string.IsNullOrWhiteSpace(game.PosterUrl))
            {
                images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, game.PosterUrl)
                {
                    RemoteUrl = game.PosterUrl
                });
            }

            return new Platform
            {
                CatalogId = game.CatalogId,
                Title = displayTitle,
                CleanTitle = game.Title.CleanSeriesTitle(),
                SortTitle = SeriesTitleNormalizer.Normalize(displayTitle, game.CatalogId),
                TitleSlug = $"{game.PlatformSlug}-{Parser.Parser.CleanSeriesTitle(game.Title)}-{game.CatalogId}",
                Overview = $"{game.Overview} — Adding this game will automatically configure the {game.PlatformName} platform (if not already in your library) and monitor '{game.Title}' under {game.RegionName}.",
                Year = game.ReleaseYear,
                FirstReleased = game.ReleaseDate,
                Status = SeriesStatusType.Ended,
                SeriesType = SeriesTypes.Standard,
                Monitored = true,
                RegionFolder = true,
                PreferredArchiveFormat = "auto",
                OriginalLanguage = Language.English,
                Genres = new List<string> { "Game", game.PlatformShortName, game.RegionName, game.VerificationSource },
                Ratings = new Ratings { Votes = 250, Value = 9.2m },
                Seasons = regions,
                Images = images
            };
        }
    }
}
