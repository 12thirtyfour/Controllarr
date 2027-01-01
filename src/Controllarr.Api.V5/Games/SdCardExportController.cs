using System.Text.RegularExpressions;
using Controllarr.Core.Bios;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Export;
using Controllarr.Core.MediaFiles.Saves;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Games
{
    public class SdCardLibraryPlatformResource
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string TitleSlug { get; set; } = string.Empty;
        public int FileCount { get; set; }
    }

    public class SdCardLibraryProfileResource
    {
        public SdCardDeviceProfile Profile { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public bool SupportsZipPerRom { get; set; }
        public bool SupportsChdForOpticalDiscs { get; set; }
        public bool SupportsRvzForGameCubeWii { get; set; }
        public List<SdCardLibraryPlatformResource> Platforms { get; set; } = new List<SdCardLibraryPlatformResource>();
    }

    public class SdCardLibraryExportRequestResource
    {
        public SdCardDeviceProfile Profile { get; set; }
        public List<int> PlatformIds { get; set; } = new List<int>();
        public string TargetMountPath { get; set; } = string.Empty;
        public bool Overwrite { get; set; }
        public bool UseCartridgeCompression { get; set; }
        public bool UseDiscCompression { get; set; }
        public bool IncludeBios { get; set; }
        public bool IncludeSaves { get; set; }
        public string? SavesSourcePath { get; set; }
        public string? ExportFilter { get; set; }
        public string? DeduplicationMode { get; set; }
    }

    [V3ApiController("sdcardexport")]
    [V5ApiController("sdcardexport")]
    public class SdCardExportController : Controller
    {
        private readonly ISdCardExporterService _sdCardExporterService;
        private readonly IPlatformService? _seriesService;
        private readonly IMediaFileService? _mediaFileService;
        private readonly IGameService? _episodeService;
        private readonly IBiosService? _biosService;
        private readonly ISaveFileConverterService _saveFileConverterService;

        public SdCardExportController(
            ISdCardExporterService sdCardExporterService,
            IPlatformService? seriesService = null,
            IMediaFileService? mediaFileService = null,
            IGameService? episodeService = null,
            IBiosService? biosService = null,
            ISaveFileConverterService? saveFileConverterService = null)
        {
            _sdCardExporterService = sdCardExporterService;
            _seriesService = seriesService;
            _mediaFileService = mediaFileService;
            _episodeService = episodeService;
            _biosService = biosService;
            _saveFileConverterService = saveFileConverterService ?? new SaveFileConverterService();
        }

        [HttpGet("library-profiles")]
        [Produces("application/json")]
        public ActionResult<IReadOnlyList<SdCardLibraryProfileResource>> GetLibraryProfiles()
        {
            if (_seriesService == null || _mediaFileService == null)
            {
                return Ok(Array.Empty<SdCardLibraryProfileResource>());
            }

            var populatedPlatforms = _seriesService.GetAllSeries()
                .Select(platform =>
                {
                    var files = (_mediaFileService.GetFilesBySeries(platform.Id) ?? new List<RomFile>())
                        .Where(f => f.RegionNumber != Controllarr.Core.MetadataSource.Game.GameCatalogProxy.RegionBios &&
                                    !Controllarr.Core.Games.RegionHelper.IsBios(f.RelativePath))
                        .ToList();
                    return new SdCardLibraryPlatformResource
                    {
                        Id = platform.Id,
                        Title = platform.Title,
                        TitleSlug = platform.TitleSlug,
                        FileCount = files.Count
                    };
                })
                .Where(p => p.FileCount > 0)
                .OrderBy(p => p.Title)
                .ToList();

            var result = new List<SdCardLibraryProfileResource>();
            foreach (var profile in _sdCardExporterService.GetSupportedProfiles())
            {
                var matchingPlatforms = populatedPlatforms
                    .Where(p => _sdCardExporterService.IsPlatformSupportedByProfile(profile.Profile, p.TitleSlug, p.Title))
                    .ToList();

                if (matchingPlatforms.Count == 0)
                {
                    continue;
                }

                result.Add(new SdCardLibraryProfileResource
                {
                    Profile = profile.Profile,
                    Name = profile.Name,
                    Category = profile.Category,
                    SupportsZipPerRom = profile.SupportsZipPerRom,
                    SupportsChdForOpticalDiscs = profile.SupportsChdForOpticalDiscs,
                    SupportsRvzForGameCubeWii = profile.SupportsRvzForGameCubeWii,
                    Platforms = matchingPlatforms
                });
            }

            return Ok(result);
        }

        [HttpPost("library")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<SdCardExportResult> ExportFromLibrary([FromBody] SdCardLibraryExportRequestResource? request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.TargetMountPath))
            {
                return BadRequest("TargetMountPath is required.");
            }

            if (_seriesService == null || _mediaFileService == null)
            {
                return BadRequest("Library services are unavailable.");
            }

            if (request.IncludeSaves &&
                !string.IsNullOrWhiteSpace(request.SavesSourcePath) &&
                request.SavesSourcePath.Contains("..", StringComparison.Ordinal))
            {
                return BadRequest("SavesSourcePath contains invalid '..' path segments.");
            }

            var exportFilter = request.ExportFilter?.Trim();
            var filterVerifiedRetail = string.Equals(exportFilter, "verifiedRetail", StringComparison.OrdinalIgnoreCase);
            var filterMonitored = string.Equals(exportFilter, "monitored", StringComparison.OrdinalIgnoreCase);
            var deduplicationMode = request.DeduplicationMode?.Trim();
            var is1g1r = string.Equals(deduplicationMode, "1g1r", StringComparison.OrdinalIgnoreCase);
            var is1g1rPerRegion = string.Equals(deduplicationMode, "1g1rPerRegion", StringComparison.OrdinalIgnoreCase);

            var items = new List<SdCardExportItem>();
            var saveCandidates = new List<(string RomPath, string PlatformSlug, string PlatformFolder, string GameTitle)>();
            foreach (var platformId in request.PlatformIds.Distinct())
            {
                var platform = _seriesService.GetSeries(platformId);
                if (platform == null || !_sdCardExporterService.IsPlatformSupportedByProfile(request.Profile, platform.TitleSlug, platform.Title))
                {
                    continue;
                }

                var files = _mediaFileService.GetFilesBySeries(platformId);
                var gamesByFileId = _episodeService != null
                    ? _episodeService.GetEpisodeBySeries(platformId)
                        .Where(g => g.RomFileId > 0)
                        .GroupBy(g => g.RomFileId)
                        .ToDictionary(g => g.Key, g => g.First())
                    : new Dictionary<int, Game>();

                var monitoredRegions = platform.Seasons != null && platform.Seasons.Count > 0
                    ? platform.Seasons.ToDictionary(r => r.RegionNumber, r => r.Monitored)
                    : null;

                var addedSourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var platformRomCandidates = new List<ExportRomCandidate>();

                foreach (var file in files)
                {
                    gamesByFileId.TryGetValue(file.Id, out var matchedGame);
                    var gameTitle = matchedGame != null
                        ? matchedGame.Title
                        : Path.GetFileNameWithoutExtension(file.RelativePath);

                    var isBios = file.RegionNumber == Controllarr.Core.MetadataSource.Game.GameCatalogProxy.RegionBios ||
                                 Controllarr.Core.Games.RegionHelper.IsBios(file.RelativePath, gameTitle);

                    if (isBios && !request.IncludeBios)
                    {
                        continue;
                    }

                    if (!isBios)
                    {
                        if (filterVerifiedRetail && !IsRetailRegion(file.RegionNumber))
                        {
                            continue;
                        }

                        if (filterMonitored)
                        {
                            if (!platform.Monitored)
                            {
                                continue;
                            }

                            if (monitoredRegions != null &&
                                monitoredRegions.TryGetValue(file.RegionNumber, out var regionMonitored) &&
                                !regionMonitored)
                            {
                                continue;
                            }

                            if (matchedGame != null && !matchedGame.Monitored)
                            {
                                continue;
                            }
                        }
                    }

                    var relativePath = file.RelativePath ?? string.Empty;
                    var sourcePath = !string.IsNullOrWhiteSpace(platform.Path)
                        ? Path.Combine(platform.Path, relativePath)
                        : relativePath;

                    if (isBios)
                    {
                        var canonicalBiosName = Path.GetFileName(sourcePath);
                        if (_biosService != null && _biosService.TryGetBiosFile(canonicalBiosName, out var matchedBios, platform.TitleSlug) && !string.IsNullOrWhiteSpace(matchedBios.FileName))
                        {
                            canonicalBiosName = matchedBios.FileName;
                        }

                        addedSourcePaths.Add(sourcePath);
                        items.Add(new SdCardExportItem
                        {
                            SourceFilePath = sourcePath,
                            PlatformFolder = platform.TitleSlug ?? platform.Title,
                            GameTitle = gameTitle,
                            IsBios = true,
                            CanonicalBiosFileName = canonicalBiosName
                        });
                        continue;
                    }

                    var exportItem = new SdCardExportItem
                    {
                        SourceFilePath = sourcePath,
                        PlatformFolder = platform.TitleSlug ?? platform.Title,
                        RegionFolder = Controllarr.Core.MetadataSource.Game.GameCatalogProxy.GetRegionDisplayName(file.RegionNumber),
                        GameTitle = gameTitle
                    };

                    var baseTitle = Controllarr.Core.MetadataSource.Game.GameCatalogProxy.ExtractBaseTitle(
                        gameTitle,
                        matchedGame?.FinaleType);
                    if (string.IsNullOrWhiteSpace(baseTitle))
                    {
                        baseTitle = gameTitle;
                    }

                    var variantText = $"{matchedGame?.FinaleType} {relativePath}";
                    platformRomCandidates.Add(new ExportRomCandidate(
                        exportItem,
                        file.RegionNumber,
                        NormalizeBaseTitleKey(baseTitle ?? string.Empty),
                        ExtractDiscKey(variantText),
                        ComputeRevisionScore(variantText),
                        IsPreReleaseOrAlt(variantText),
                        HasCrcDisambiguationSuffix(relativePath),
                        relativePath,
                        platform.TitleSlug ?? string.Empty));
                }

                var selectedCandidates = ApplyDeduplicationMode(platformRomCandidates, is1g1r, is1g1rPerRegion);
                foreach (var candidate in selectedCandidates)
                {
                    addedSourcePaths.Add(candidate.Item.SourceFilePath);
                    items.Add(candidate.Item);

                    if (request.IncludeSaves)
                    {
                        saveCandidates.Add((candidate.Item.SourceFilePath, candidate.PlatformSlug, candidate.Item.PlatformFolder, candidate.Item.GameTitle));
                    }
                }

                if (request.IncludeBios && _biosService != null)
                {
                    var catalogBios = _biosService.GetCatalog(platform.TitleSlug);
                    foreach (var bios in catalogBios)
                    {
                        var biosSourcePath = !string.IsNullOrWhiteSpace(bios.FullPath)
                            ? bios.FullPath
                            : ResolveBiosSourcePath(bios.ResolvedPath, bios.FileName, platform.Path);

                        if (!bios.IsVerified ||
                            string.IsNullOrWhiteSpace(biosSourcePath) ||
                            addedSourcePaths.Contains(biosSourcePath))
                        {
                            continue;
                        }

                        addedSourcePaths.Add(biosSourcePath);
                        items.Add(new SdCardExportItem
                        {
                            SourceFilePath = biosSourcePath,
                            PlatformFolder = platform.TitleSlug ?? platform.Title,
                            GameTitle = bios.FileName,
                            IsBios = true,
                            CanonicalBiosFileName = bios.FileName
                        });
                    }
                }
            }

            var result = _sdCardExporterService.ExportToSdCard(
                request.Profile,
                request.TargetMountPath,
                items,
                request.Overwrite,
                request.UseCartridgeCompression,
                request.UseDiscCompression);

            if (request.IncludeSaves)
            {
                ExportConvertedSaves(request, saveCandidates, result);
            }

            return Ok(result);
        }

        private void ExportConvertedSaves(
            SdCardLibraryExportRequestResource request,
            List<(string RomPath, string PlatformSlug, string PlatformFolder, string GameTitle)> saveCandidates,
            SdCardExportResult result)
        {
            var exportedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var normalizedSavesSource = !string.IsNullOrWhiteSpace(request.SavesSourcePath)
                ? Path.GetFullPath(request.SavesSourcePath)
                : null;

            foreach (var candidate in saveCandidates)
            {
                var romBaseName = Path.GetFileNameWithoutExtension(candidate.RomPath);
                if (string.IsNullOrWhiteSpace(romBaseName))
                {
                    continue;
                }

                var searchDirs = new List<string>();
                var romDir = Path.GetDirectoryName(candidate.RomPath);
                if (!string.IsNullOrWhiteSpace(romDir))
                {
                    searchDirs.Add(romDir);
                    searchDirs.Add(Path.Combine(romDir, "Saves"));
                }

                if (!string.IsNullOrWhiteSpace(normalizedSavesSource))
                {
                    searchDirs.Add(normalizedSavesSource);
                    if (!string.IsNullOrWhiteSpace(candidate.PlatformSlug))
                    {
                        searchDirs.Add(Path.Combine(normalizedSavesSource, candidate.PlatformSlug));
                    }
                }

                foreach (var dir in searchDirs.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!Directory.Exists(dir))
                    {
                        continue;
                    }

                    foreach (var filePath in Directory.EnumerateFiles(dir))
                    {
                        var ext = Path.GetExtension(filePath);
                        if (!_saveFileConverterService.IsSupportedSaveExtension(ext))
                        {
                            continue;
                        }

                        var saveBaseName = Path.GetFileNameWithoutExtension(filePath);
                        if (!string.Equals(saveBaseName, romBaseName, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(saveBaseName, candidate.GameTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (_sdCardExporterService.ExportConvertedSave(
                                request.Profile,
                                request.TargetMountPath,
                                candidate.PlatformFolder,
                                candidate.PlatformSlug,
                                candidate.GameTitle,
                                filePath,
                                request.Overwrite,
                                _saveFileConverterService,
                                result,
                                exportedTargets))
                        {
                            break;
                        }
                    }
                }
            }
        }

        private static readonly Regex DiscKeyRegex = new Regex(
            @"\b((?:Disc|Disk|Side)\s*[A-Z0-9]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RevNumberRegex = new Regex(
            @"\bRev\s*(\d+(?:\.\d+)?|[A-Z])\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex VersionNumberRegex = new Regex(
            @"\bv(\d+)(?:\.(\d+))?(?:\.(\d+))?\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PreReleaseOrAltRegex = new Regex(
            @"\((?:Proto|Beta|Demo|Sample|Kiosk|Debug|Alt)(?:\b|[^)]*)\)|\b(?:Proto|Beta|Demo|Sample|Kiosk|Debug|Alt\s*\d+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CrcSuffixRegex = new Regex(
            @"\([0-9A-Fa-f]{8}\)$",
            RegexOptions.Compiled);

        private sealed record ExportRomCandidate(
            SdCardExportItem Item,
            int RegionNumber,
            string BaseTitleKey,
            string DiscKey,
            int RevisionScore,
            bool IsPreRelease,
            bool HasCrcSuffix,
            string RelativePath,
            string PlatformSlug);

        private static List<ExportRomCandidate> ApplyDeduplicationMode(
            List<ExportRomCandidate> candidates,
            bool is1g1r,
            bool is1g1rPerRegion)
        {
            if ((!is1g1r && !is1g1rPerRegion) || candidates.Count <= 1)
            {
                return candidates;
            }

            var selected = new List<ExportRomCandidate>();

            if (is1g1rPerRegion)
            {
                foreach (var regionGroup in candidates.GroupBy(c => (c.BaseTitleKey, c.RegionNumber)))
                {
                    foreach (var discGroup in regionGroup.GroupBy(c => c.DiscKey, StringComparer.OrdinalIgnoreCase))
                    {
                        selected.Add(SelectBestCandidate(discGroup));
                    }
                }

                return selected;
            }

            // Global 1G1R: pick the winning region per game title, then retain all discs for that winning region.
            foreach (var titleGroup in candidates.GroupBy(c => c.BaseTitleKey, StringComparer.OrdinalIgnoreCase))
            {
                var winner = titleGroup
                    .OrderBy(c => c.IsPreRelease ? 1 : 0)
                    .ThenBy(c => Controllarr.Core.MetadataSource.Game.GameCatalogProxy.GetRegionPriority(c.RegionNumber))
                    .ThenByDescending(c => c.RevisionScore)
                    .ThenBy(c => c.HasCrcSuffix ? 1 : 0)
                    .ThenBy(c => c.RelativePath, StringComparer.OrdinalIgnoreCase)
                    .First();

                var winningRegionEntries = titleGroup.Where(c => c.RegionNumber == winner.RegionNumber);
                foreach (var discGroup in winningRegionEntries.GroupBy(c => c.DiscKey, StringComparer.OrdinalIgnoreCase))
                {
                    selected.Add(SelectBestCandidate(discGroup));
                }
            }

            return selected;
        }

        private static ExportRomCandidate SelectBestCandidate(IEnumerable<ExportRomCandidate> group)
        {
            return group
                .OrderBy(c => c.IsPreRelease ? 1 : 0)
                .ThenByDescending(c => c.RevisionScore)
                .ThenBy(c => c.HasCrcSuffix ? 1 : 0)
                .ThenBy(c => c.RelativePath, StringComparer.OrdinalIgnoreCase)
                .First();
        }

        private static string NormalizeBaseTitleKey(string? title)
        {
            var normalized = (title ?? string.Empty).Trim();
            if (normalized.StartsWith("The ", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring(4).Trim();
            }

            return normalized.ToLowerInvariant();
        }

        private static string ExtractDiscKey(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            var match = DiscKeyRegex.Match(text);
            return match.Success
                ? Regex.Replace(match.Groups[1].Value.Trim(), @"\s+", " ").ToLowerInvariant()
                : string.Empty;
        }

        private static int ComputeRevisionScore(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0;
            }

            var revMatch = RevNumberRegex.Match(text);
            if (revMatch.Success)
            {
                var token = revMatch.Groups[1].Value.Trim();
                if (int.TryParse(token, out var revNum))
                {
                    return 1000 + revNum;
                }

                if (token.Length == 1 && char.IsLetter(token[0]))
                {
                    return 1000 + (char.ToUpperInvariant(token[0]) - 'A' + 1);
                }
            }

            var verMatch = VersionNumberRegex.Match(text);
            if (verMatch.Success && int.TryParse(verMatch.Groups[1].Value, out var major))
            {
                var minor = verMatch.Groups[2].Success && int.TryParse(verMatch.Groups[2].Value, out var m) ? m : 0;
                var patch = verMatch.Groups[3].Success && int.TryParse(verMatch.Groups[3].Value, out var p) ? p : 0;
                return (major * 1000) + (minor * 10) + patch;
            }

            return 0;
        }

        private static bool IsPreReleaseOrAlt(string text)
        {
            return !string.IsNullOrWhiteSpace(text) && PreReleaseOrAltRegex.IsMatch(text);
        }

        private static bool HasCrcDisambiguationSuffix(string? relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return false;
            }

            var nameNoExt = Path.GetFileNameWithoutExtension(relativePath);
            return !string.IsNullOrWhiteSpace(nameNoExt) && CrcSuffixRegex.IsMatch(nameNoExt);
        }

        private static bool IsRetailRegion(int regionNumber)
        {
            return regionNumber == Controllarr.Core.MetadataSource.Game.GameCatalogProxy.RegionUsa ||
                   regionNumber == Controllarr.Core.MetadataSource.Game.GameCatalogProxy.RegionEurope ||
                   regionNumber == Controllarr.Core.MetadataSource.Game.GameCatalogProxy.RegionJapan ||
                   regionNumber == Controllarr.Core.MetadataSource.Game.GameCatalogProxy.RegionOtherRegions;
        }

        private static string? ResolveBiosSourcePath(string? resolvedPath, string? fileName, string? platformPath)
        {
            if (string.IsNullOrWhiteSpace(resolvedPath))
            {
                return null;
            }

            if (Path.IsPathRooted(resolvedPath))
            {
                return resolvedPath;
            }

            if (!string.IsNullOrWhiteSpace(platformPath) && !string.IsNullOrWhiteSpace(fileName))
            {
                var safeFileName = Path.GetFileName(fileName);
                if (!string.IsNullOrWhiteSpace(safeFileName))
                {
                    return Path.Combine(platformPath, "BIOS", safeFileName);
                }
            }

            return resolvedPath;
        }
    }
}
