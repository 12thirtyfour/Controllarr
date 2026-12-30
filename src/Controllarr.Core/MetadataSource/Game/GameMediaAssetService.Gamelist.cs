using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameMediaAssetService
    {
        private static string BuildAssetEndpointUrl(int gameId, string assetType, string resolvedPath)
        {
            if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
            {
                return null;
            }

            var ticks = File.GetLastWriteTimeUtc(resolvedPath).Ticks;
            return $"/api/v5/gamemetadata/game/{gameId}/asset/{assetType}?v={ticks}";
        }

        private bool TryLoadGameMediaContext(int gameId, out Platforms.Game game, out Platform platform, out RomFile romFile)
        {
            game = null;
            platform = null;
            romFile = null;

            if (gameId <= 0 || _episodeService == null || _seriesService == null)
            {
                return false;
            }

            try
            {
                game = _episodeService.GetEpisode(gameId);
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to load game {0} for media context", gameId);
                return false;
            }

            if (game == null || game.PlatformId <= 0)
            {
                return false;
            }

            try
            {
                platform = _seriesService.GetSeries(game.PlatformId);
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to load platform {0} for media context", game.PlatformId);
                return false;
            }

            if (platform == null || string.IsNullOrWhiteSpace(platform.Path))
            {
                return false;
            }

            if (game.RomFileId > 0 && _mediaFileService != null)
            {
                try
                {
                    romFile = _mediaFileService.Get(game.RomFileId);
                }
                catch (Exception ex)
                {
                    _logger?.Trace(ex, "Unable to load ROM file {0} for media context", game.RomFileId);
                    romFile = null;
                }
            }

            return true;
        }

        private string ResolveGameMediaAssetPathInternal(
            Platform platform,
            Platforms.Game game,
            RomFile romFile,
            GamelistGameEntry gamelistEntry,
            string assetType)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || string.IsNullOrWhiteSpace(assetType))
            {
                return null;
            }

            var normalizedType = assetType.Trim().ToLowerInvariant();
            if (!AllowedAssetExtensionsByType.TryGetValue(normalizedType, out var allowedExtensions))
            {
                return null;
            }

            var candidateStems = BuildCandidateAssetStems(game, romFile);
            var mediaTypeDir = Path.Combine(platform.Path, "media", normalizedType);

            foreach (var stem in candidateStems)
            {
                foreach (var ext in allowedExtensions)
                {
                    var candidate = Path.Combine(mediaTypeDir, $"{stem}{ext}");
                    if (IsNonEmptyFileWithinRoot(candidate, platform.Path))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
            }

            if (gamelistEntry != null)
            {
                var rawGamelistAsset = normalizedType switch
                {
                    "box2d" => gamelistEntry.Image,
                    "box3d" => gamelistEntry.Thumbnail,
                    "marquee" => gamelistEntry.Marquee,
                    "videos" => gamelistEntry.Video,
                    "manuals" => gamelistEntry.Manual,
                    _ => null
                };

                if (!string.IsNullOrWhiteSpace(rawGamelistAsset))
                {
                    var normalizedRel = rawGamelistAsset.Trim().Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                    var candidate = Path.IsPathRooted(normalizedRel)
                        ? normalizedRel
                        : Path.Combine(platform.Path, normalizedRel);

                    var ext = Path.GetExtension(candidate);
                    if (!string.IsNullOrWhiteSpace(ext) &&
                        allowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase) &&
                        IsNonEmptyFileWithinRoot(candidate, platform.Path))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
            }

            return null;
        }

        private static List<string> BuildCandidateAssetStems(Platforms.Game game, RomFile romFile)
        {
            var stems = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddStem(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return;
                }

                var trimmed = raw.Trim();
                if (seen.Add(trimmed))
                {
                    stems.Add(trimmed);
                }

                var sanitized = SanitizeAssetFileStem(trimmed);
                if (!string.IsNullOrWhiteSpace(sanitized) && seen.Add(sanitized))
                {
                    stems.Add(sanitized);
                }
            }

            if (!string.IsNullOrWhiteSpace(romFile?.RelativePath))
            {
                var romStem = Path.GetFileNameWithoutExtension(romFile.RelativePath);
                AddStem(romStem);
                AddStem(StripDiscAndParentheticalSuffixes(romStem, stripAllParens: false));
                AddStem(StripDiscAndParentheticalSuffixes(romStem, stripAllParens: true));
            }

            if (!string.IsNullOrWhiteSpace(game?.Title))
            {
                AddStem(game.Title);
                AddStem(StripDiscAndParentheticalSuffixes(game.Title, stripAllParens: false));
                AddStem(StripDiscAndParentheticalSuffixes(game.Title, stripAllParens: true));
            }

            return stems;
        }

        private static string SanitizeAssetFileStem(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            return name
                .Replace('&', '_')
                .Replace('*', '_')
                .Replace('/', '_')
                .Replace(':', '_')
                .Replace('`', '_')
                .Replace('<', '_')
                .Replace('>', '_')
                .Replace('?', '_')
                .Replace('\\', '_')
                .Replace('|', '_');
        }

        private static string StripDiscAndParentheticalSuffixes(string stem, bool stripAllParens)
        {
            if (string.IsNullOrWhiteSpace(stem))
            {
                return string.Empty;
            }

            var current = DiscSuffixStripRegex.Replace(stem, string.Empty);
            if (stripAllParens)
            {
                current = TrailingParenTagsRegex.Replace(current, string.Empty);
            }

            return Regex.Replace(current, @"\s{2,}", " ").Trim();
        }

        private static bool IsNonEmptyFileWithinRoot(string candidatePath, string platformRoot)
        {
            if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(platformRoot))
            {
                return false;
            }

            try
            {
                var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(platformRoot)) + Path.DirectorySeparatorChar;
                var fullCandidate = Path.GetFullPath(candidatePath);

                if (!fullCandidate.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return File.Exists(fullCandidate) && new FileInfo(fullCandidate).Length > 0;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                StaticLogger.Trace(ex, "Invalid or inaccessible asset path {0}", candidatePath);
                return false;
            }
        }

        private GamelistGameEntry FindMatchingGamelistEntry(Platform platform, Platforms.Game game, RomFile romFile)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path))
            {
                return null;
            }

            var gamelistPath = Path.Combine(platform.Path, "gamelist.xml");
            if (!File.Exists(gamelistPath))
            {
                return null;
            }

            try
            {
                var doc = XDocument.Load(gamelistPath);
                var gameElements = doc.Root?.Elements("game");
                if (gameElements == null)
                {
                    return null;
                }

                var targetRelativeNorm = NormalizeGamelistPath(romFile?.RelativePath);
                var targetFileName = !string.IsNullOrWhiteSpace(targetRelativeNorm)
                    ? Path.GetFileName(targetRelativeNorm)
                    : null;

                XElement filenameMatch = null;
                XElement titleMatch = null;

                foreach (var el in gameElements)
                {
                    var elPath = NormalizeGamelistPath(el.Element("path")?.Value);
                    if (!string.IsNullOrWhiteSpace(targetRelativeNorm) && !string.IsNullOrWhiteSpace(elPath))
                    {
                        if (string.Equals(elPath, targetRelativeNorm, StringComparison.OrdinalIgnoreCase))
                        {
                            return ParseGamelistEntry(el);
                        }

                        if (filenameMatch == null &&
                            !string.IsNullOrWhiteSpace(targetFileName) &&
                            string.Equals(Path.GetFileName(elPath), targetFileName, StringComparison.OrdinalIgnoreCase))
                        {
                            filenameMatch = el;
                        }
                    }

                    if (titleMatch == null && !string.IsNullOrWhiteSpace(game?.Title))
                    {
                        var elName = el.Element("name")?.Value?.Trim();
                        if (!string.IsNullOrWhiteSpace(elName) &&
                            string.Equals(elName, game.Title.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            titleMatch = el;
                        }
                    }
                }

                var bestMatch = filenameMatch ?? titleMatch;
                return bestMatch != null ? ParseGamelistEntry(bestMatch) : null;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to parse gamelist.xml for platform {0}", platform.Title);
                return null;
            }
        }

        private static string NormalizeGamelistPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            var norm = path.Trim().Replace('\\', '/');
            if (norm.StartsWith("./", StringComparison.Ordinal))
            {
                norm = norm[2..];
            }

            return norm.TrimStart('/');
        }

        private static GamelistGameEntry ParseGamelistEntry(XElement el)
        {
            string ReadValue(string name)
            {
                var value = el.Element(name)?.Value?.Trim();
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            return new GamelistGameEntry
            {
                Description = ReadValue("desc"),
                ReleaseDate = ReadValue("releasedate"),
                Developer = ReadValue("developer"),
                Publisher = ReadValue("publisher"),
                Genre = ReadValue("genre"),
                Players = ReadValue("players"),
                Rating = ReadValue("rating"),
                Image = ReadValue("image"),
                Thumbnail = ReadValue("thumbnail"),
                Marquee = ReadValue("marquee"),
                Video = ReadValue("video"),
                Manual = ReadValue("manual")
            };
        }

        private static string FormatGamelistReleaseDate(string rawDate)
        {
            if (string.IsNullOrWhiteSpace(rawDate))
            {
                return null;
            }

            var trimmed = rawDate.Trim();
            string[] formats = ["yyyyMMdd'T'HHmmss", "yyyyMMdd", "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm:ss"];
            if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) &&
                parsed.Year >= 1970)
            {
                return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            return null;
        }

        private sealed class GamelistGameEntry
        {
            public string Description { get; set; }
            public string ReleaseDate { get; set; }
            public string Developer { get; set; }
            public string Publisher { get; set; }
            public string Genre { get; set; }
            public string Players { get; set; }
            public string Rating { get; set; }
            public string Image { get; set; }
            public string Thumbnail { get; set; }
            public string Marquee { get; set; }
            public string Video { get; set; }
            public string Manual { get; set; }
        }
    }
}
