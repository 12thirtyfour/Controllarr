using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MetadataSource.Game
{
    internal static class DatVerificationMatrixBuilder
    {
        internal static DatVerificationMatrixModel BuildMatrix(
            IDatCacheService datCacheService,
            IPlatformService seriesService,
            IGameCatalogService gameCatalogService)
        {
            var result = new DatVerificationMatrixModel();
            var datFiles = datCacheService?.GetAllDatFiles() ?? new List<DatFile>();
            var entryStats = (datCacheService?.GetDatFileEntryStats() ?? new List<DatFileEntryStats>())
                .ToDictionary(s => s.DatFileId);
            var librarySeries = seriesService?.GetAllSeries() ?? new List<Platform>();

            var librarySlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rowsByKey = new Dictionary<string, DatVerificationMatrixRowModel>(StringComparer.OrdinalIgnoreCase);

            foreach (var series in librarySeries)
            {
                if (series == null)
                {
                    continue;
                }

                var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(series.TitleSlug, series.Title);
                var platformKey = !string.IsNullOrWhiteSpace(normalizedSlug) ? normalizedSlug : $"series:{series.Id}";
                librarySlugs.Add(platformKey);

                if (!rowsByKey.ContainsKey(platformKey))
                {
                    var canonicalName = !string.IsNullOrWhiteSpace(normalizedSlug) &&
                                        PlatformCatalogService.CanonicalPlatformNames.TryGetValue(normalizedSlug, out var knownName)
                        ? knownName
                        : series.Title;

                    rowsByKey[platformKey] = new DatVerificationMatrixRowModel
                    {
                        PlatformKey = platformKey,
                        PlatformSlug = normalizedSlug ?? string.Empty,
                        PlatformName = !string.IsNullOrWhiteSpace(canonicalName) ? canonicalName : series.Title,
                        InLibrary = true
                    };
                }
            }

            foreach (var datFile in datFiles)
            {
                if (datFile == null)
                {
                    continue;
                }

                entryStats.TryGetValue(datFile.Id, out var stats);
                var count = stats?.TotalEntries ?? 0;
                if (count == 0)
                {
                    continue;
                }

                var (platformKey, platformSlug, platformName) = ResolveDatPlatformIdentity(datFile, gameCatalogService);

                if (!rowsByKey.TryGetValue(platformKey, out var row))
                {
                    row = new DatVerificationMatrixRowModel
                    {
                        PlatformKey = platformKey,
                        PlatformSlug = platformSlug ?? string.Empty,
                        PlatformName = platformName,
                        InLibrary = !string.IsNullOrWhiteSpace(platformSlug) && librarySlugs.Contains(platformSlug)
                    };
                    rowsByKey[platformKey] = row;
                }
                else if (string.IsNullOrWhiteSpace(row.PlatformSlug) && !string.IsNullOrWhiteSpace(platformSlug))
                {
                    row.PlatformSlug = platformSlug;
                }

                var sourceType = ClassifyDatSource(datFile);
                switch (sourceType)
                {
                    case "No-Intro":
                        row.HasNoIntro = true;
                        break;
                    case "Redump":
                        row.HasRedump = true;
                        break;
                    case "HTGDB":
                        row.HasSmdb = true;
                        break;
                    case "TOSEC":
                        row.HasTosec = true;
                        break;
                    default:
                        if (!string.IsNullOrWhiteSpace(sourceType) &&
                            !row.SupplementalSources.Contains(sourceType, StringComparer.OrdinalIgnoreCase))
                        {
                            row.SupplementalSources.Add(sourceType);
                        }

                        break;
                }

                row.Databases.Add(new DatDatabaseSummaryModel
                {
                    Id = datFile.Id,
                    Name = datFile.Name ?? string.Empty,
                    SourceType = sourceType,
                    Category = datFile.Category ?? string.Empty,
                    Version = datFile.Version ?? string.Empty,
                    EntryCount = count,
                    CreatedAt = datFile.CreatedAt
                });

                row.TotalEntries += count;
                row.Crc32Count += stats?.Crc32Count ?? 0;
                row.Md5Count += stats?.Md5Count ?? 0;
                row.Sha1Count += stats?.Sha1Count ?? 0;
                row.Sha256Count += stats?.Sha256Count ?? 0;
                row.ChdSha1Count += stats?.ChdSha1Count ?? 0;

                if (datFile.CreatedAt > DateTime.MinValue &&
                    (!row.LastUpdatedUtc.HasValue || datFile.CreatedAt > row.LastUpdatedUtc.Value))
                {
                    row.LastUpdatedUtc = datFile.CreatedAt;
                }
            }

            result.Rows = rowsByKey.Values
                .OrderByDescending(r => r.InLibrary)
                .ThenByDescending(r => r.Databases.Count > 0)
                .ThenBy(r => r.PlatformName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var row in result.Rows)
            {
                row.Databases = row.Databases
                    .OrderByDescending(d => d.EntryCount)
                    .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                row.SupplementalSources.Sort(StringComparer.OrdinalIgnoreCase);

                if (row.Databases.Count > 0)
                {
                    result.CachedPlatformCount++;
                }

                result.TotalDatabases += row.Databases.Count;
                result.TotalVerifiedEntries += row.TotalEntries;
                result.TotalCrc32 += row.Crc32Count;
                result.TotalMd5 += row.Md5Count;
                result.TotalSha1 += row.Sha1Count;
                result.TotalSha256 += row.Sha256Count;
                result.TotalChdSha1 += row.ChdSha1Count;
            }

            return result;
        }

        internal static List<DatVerificationEntrySampleModel> GetEntries(
            IDatCacheService datCacheService,
            IGameCatalogService gameCatalogService,
            string platformKey,
            string query = null,
            int limit = 50)
        {
            if (string.IsNullOrWhiteSpace(platformKey) || datCacheService == null)
            {
                return new List<DatVerificationEntrySampleModel>();
            }

            var datFiles = datCacheService.GetAllDatFiles() ?? new List<DatFile>();
            var matchingFiles = new Dictionary<int, string>();

            foreach (var datFile in datFiles)
            {
                if (datFile == null)
                {
                    continue;
                }

                var (resolvedKey, _, _) = ResolveDatPlatformIdentity(datFile, gameCatalogService);
                if (string.Equals(resolvedKey, platformKey.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    matchingFiles[datFile.Id] = datFile.Name ?? string.Empty;
                }
            }

            if (matchingFiles.Count == 0)
            {
                return new List<DatVerificationEntrySampleModel>();
            }

            var entries = datCacheService.SearchEntriesForDatFiles(matchingFiles.Keys.ToList(), query, limit) ?? new List<DatEntry>();

            return entries.Select(e => new DatVerificationEntrySampleModel
            {
                Id = e.Id,
                GameName = e.GameName ?? string.Empty,
                RomName = e.RomName ?? string.Empty,
                Region = e.Region ?? string.Empty,
                Size = e.Size,
                SourceDatabase = matchingFiles.TryGetValue(e.DatFileId, out var dbName) ? dbName : string.Empty,
                Crc32 = !string.IsNullOrWhiteSpace(e.Crc32) && !string.Equals(e.Crc32.Trim(), "00000000", StringComparison.OrdinalIgnoreCase)
                    ? e.Crc32.Trim().ToLowerInvariant()
                    : string.Empty,
                Md5 = e.Md5?.Trim().ToLowerInvariant() ?? string.Empty,
                Sha1 = e.Sha1?.Trim().ToLowerInvariant() ?? string.Empty,
                Sha256 = e.Sha256?.Trim().ToLowerInvariant() ?? string.Empty,
                ChdSha1 = e.ChdSha1?.Trim().ToLowerInvariant() ?? string.Empty
            }).ToList();
        }

        private static (string PlatformKey, string PlatformSlug, string PlatformName) ResolveDatPlatformIdentity(
            DatFile datFile,
            IGameCatalogService gameCatalogService)
        {
            var desc = (datFile.Description ?? string.Empty).Trim();
            var name = (datFile.Name ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(desc) && PlatformCatalogService.KnownPlatformSlugs.Contains(desc))
            {
                var slug = desc.ToLowerInvariant();
                var platformName = ResolvePlatformDisplayName(slug, desc, gameCatalogService);
                return (slug, slug, platformName);
            }

            var inferred = gameCatalogService?.InferPlatformForText($"{name} {desc}");
            if (inferred != null && !string.IsNullOrWhiteSpace(inferred.Slug))
            {
                var slug = inferred.Slug.Trim().ToLowerInvariant();
                var platformName = !string.IsNullOrWhiteSpace(inferred.Name)
                    ? inferred.Name
                    : ResolvePlatformDisplayName(slug, name, gameCatalogService);
                return (slug, slug, platformName);
            }

            var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(desc, name);
            if (!string.IsNullOrWhiteSpace(normalizedSlug) &&
                (PlatformCatalogService.KnownPlatformSlugs.Contains(normalizedSlug) ||
                 PlatformCatalogService.CanonicalPlatformNames.ContainsKey(normalizedSlug)))
            {
                return (normalizedSlug, normalizedSlug, ResolvePlatformDisplayName(normalizedSlug, name, gameCatalogService));
            }

            var fallbackName = !string.IsNullOrWhiteSpace(desc) &&
                               !desc.Equals("Hardware Target Game Database (HTGDB)", StringComparison.OrdinalIgnoreCase) &&
                               !desc.Equals("Hardware Target Game Database (SMDB)", StringComparison.OrdinalIgnoreCase)
                ? desc
                : (!string.IsNullOrWhiteSpace(name) ? name : $"Database #{datFile.Id}");

            return ($"dat:{datFile.Id}", string.Empty, fallbackName);
        }

        private static string ResolvePlatformDisplayName(string slug, string fallback, IGameCatalogService gameCatalogService)
        {
            if (PlatformCatalogService.CanonicalPlatformNames.TryGetValue(slug, out var canonical) &&
                !string.IsNullOrWhiteSpace(canonical))
            {
                return canonical;
            }

            if (gameCatalogService != null &&
                gameCatalogService.TryGetPlatformEntryBySlug(slug, out var entry) &&
                !string.IsNullOrWhiteSpace(entry?.Name))
            {
                return entry.Name;
            }

            return !string.IsNullOrWhiteSpace(fallback) ? fallback : slug;
        }

        private static string ClassifyDatSource(DatFile datFile)
        {
            var category = (datFile.Category ?? string.Empty).Trim();
            var name = (datFile.Name ?? string.Empty).Trim();
            var author = (datFile.Author ?? string.Empty).Trim();

            return ClassifySourceText($"{category} {name}") ??
                   ClassifySourceText(author) ??
                   (!string.IsNullOrWhiteSpace(category) ? category : "Custom DAT");
        }

        private static string ClassifySourceText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (text.Contains("No-Intro", StringComparison.OrdinalIgnoreCase))
            {
                return "No-Intro";
            }

            if (text.Contains("Redump", StringComparison.OrdinalIgnoreCase))
            {
                return "Redump";
            }

            if (text.Contains("SMDB", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("SmokeMonster", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("HTGDB", StringComparison.OrdinalIgnoreCase))
            {
                return "HTGDB";
            }

            if (text.Contains("TOSEC", StringComparison.OrdinalIgnoreCase))
            {
                return "TOSEC";
            }

            if (text.Contains("NSWDB", StringComparison.OrdinalIgnoreCase))
            {
                return "NSWDB";
            }

            if (text.Contains("GameTDB", StringComparison.OrdinalIgnoreCase))
            {
                return "GameTDB";
            }

            if (text.Contains("FBNeo", StringComparison.OrdinalIgnoreCase))
            {
                return "FBNeo";
            }

            if (text.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase))
            {
                return "Homebrew";
            }

            if (text.Contains("Hacks", StringComparison.OrdinalIgnoreCase))
            {
                return "ROM Hacks";
            }

            if (text.Contains("Libretro", StringComparison.OrdinalIgnoreCase))
            {
                return "Libretro";
            }

            return null;
        }
    }
}
