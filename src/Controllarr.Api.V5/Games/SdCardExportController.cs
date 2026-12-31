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

                    var sourcePath = !string.IsNullOrWhiteSpace(platform.Path)
                        ? Path.Combine(platform.Path, file.RelativePath)
                        : file.RelativePath;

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

                    addedSourcePaths.Add(sourcePath);
                    items.Add(new SdCardExportItem
                    {
                        SourceFilePath = sourcePath,
                        PlatformFolder = platform.TitleSlug ?? platform.Title,
                        RegionFolder = Controllarr.Core.MetadataSource.Game.GameCatalogProxy.GetRegionDisplayName(file.RegionNumber),
                        GameTitle = gameTitle
                    });

                    if (request.IncludeSaves)
                    {
                        saveCandidates.Add((sourcePath, platform.TitleSlug ?? string.Empty, platform.TitleSlug ?? platform.Title, gameTitle));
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
