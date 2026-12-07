using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles.GameImport
{
    public interface IMakeImportDecision
    {
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series);
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series, bool filterExistingFiles);
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource);
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource, bool filterExistingFiles);
        ImportDecision GetDecision(LocalEpisode localEpisode, DownloadClientItem downloadClientItem);
    }

    public class ImportDecisionMaker : IMakeImportDecision
    {
        private readonly IEnumerable<IImportDecisionEngineSpecification> _specifications;
        private readonly IMediaFileService _mediaFileService;
        private readonly IAggregationService _aggregationService;
        private readonly IDiskProvider _diskProvider;
        private readonly IDetectSample _detectSample;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly ILocalGameCustomFormatCalculationService _formatCalculator;
        private readonly IUnmanagedDiskScanner _unmanagedDiskScanner;
        private readonly Logger _logger;

        public ImportDecisionMaker(IEnumerable<IImportDecisionEngineSpecification> specifications,
                                   IMediaFileService mediaFileService,
                                   IAggregationService aggregationService,
                                   IDiskProvider diskProvider,
                                   IDetectSample detectSample,
                                   ITrackedDownloadService trackedDownloadService,
                                   ILocalGameCustomFormatCalculationService formatCalculator,
                                   Logger logger,
                                   IUnmanagedDiskScanner unmanagedDiskScanner)
        {
            _specifications = specifications;
            _mediaFileService = mediaFileService;
            _aggregationService = aggregationService;
            _diskProvider = diskProvider;
            _detectSample = detectSample;
            _trackedDownloadService = trackedDownloadService;
            _formatCalculator = formatCalculator;
            _logger = logger;
            _unmanagedDiskScanner = unmanagedDiskScanner;
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series)
        {
            return GetImportDecisions(videoFiles, series, false);
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series, bool filterExistingFiles)
        {
            return GetImportDecisions(videoFiles, series, null, null, null, false, filterExistingFiles);
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource)
        {
            return GetImportDecisions(videoFiles, series, downloadClientItem, downloadClientItemInfo, folderInfo, sceneSource, true);
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Platform series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource, bool filterExistingFiles)
        {
            var newFiles = filterExistingFiles ? _mediaFileService.FilterExistingFiles(videoFiles.ToList(), series) : videoFiles.ToList();

            _logger.Debug("Analyzing {0}/{1} files.", newFiles.Count, videoFiles.Count);

            // If not importing from a scene source (series folder for example), then assume all files are not samples
            // to avoid using media info on every file needlessly (especially if Analyse Media Files is disabled).
            var nonSampleVideoFileCount = sceneSource ? GetNonSampleVideoFileCount(newFiles, series, downloadClientItemInfo, folderInfo) : videoFiles.Count;

            var decisions = new List<ImportDecision>();

            if (newFiles.Count > 1)
            {
                _unmanagedDiskScanner?.PrecomputeHashes(newFiles, series);
            }

            foreach (var file in newFiles)
            {
                var localEpisode = new LocalEpisode
                {
                    Series = series,
                    DownloadClientEpisodeInfo = downloadClientItemInfo,
                    DownloadItem = downloadClientItem,
                    FolderEpisodeInfo = folderInfo,
                    Path = file,
                    SceneSource = sceneSource,
                    ExistingFile = series.Path.IsParentPath(file),
                    OtherVideoFiles = nonSampleVideoFileCount > 1
                };

                decisions.AddIfNotNull(GetDecision(localEpisode, downloadClientItem, nonSampleVideoFileCount > 1));
            }

            return decisions;
        }

        public ImportDecision GetDecision(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            var reasons = _specifications.Select(c => EvaluateSpec(c, localEpisode, downloadClientItem))
                                         .Where(c => c != null);

            return new ImportDecision(localEpisode, reasons.ToArray());
        }

        private ImportDecision GetDecision(LocalEpisode localEpisode, DownloadClientItem downloadClientItem, bool otherFiles)
        {
            ImportDecision decision = null;

            try
            {
                var isRom = MediaFileExtensions.RomExtensions.Contains(Path.GetExtension(localEpisode.Path));
                var fileEpisodeInfo = isRom ? null : Parser.Parser.ParsePath(localEpisode.Path);
                var trackedDownload = downloadClientItem?.DownloadId.IsNotNullOrWhiteSpace() == true
                    ? _trackedDownloadService.Find(downloadClientItem.DownloadId)
                    : null;

                if (!otherFiles && fileEpisodeInfo == null && trackedDownload?.RemoteEpisode?.Episodes?.Any() == true)
                {
                    fileEpisodeInfo = trackedDownload.RemoteEpisode.ParsedEpisodeInfo ?? new ParsedEpisodeInfo
                    {
                        ReleaseTitle = downloadClientItem.Title,
                        SeriesTitle = trackedDownload.RemoteEpisode.Series?.Title,
                        SeasonNumber = trackedDownload.RemoteEpisode.Episodes.First().SeasonNumber,
                        EpisodeNumbers = trackedDownload.RemoteEpisode.Episodes.Select(e => e.EpisodeNumber).ToArray(),
                        Quality = trackedDownload.RemoteEpisode.ParsedEpisodeInfo?.Quality ?? new Qualities.QualityModel(Qualities.Quality.Unknown),
                        Languages = trackedDownload.RemoteEpisode.Languages
                    };
                }

                if (fileEpisodeInfo == null && isRom)
                {
                    var parsedRom = RomParser.ParseRomName(Path.GetFileName(localEpisode.Path));
                    fileEpisodeInfo = new ParsedEpisodeInfo
                    {
                        ReleaseTitle = parsedRom?.GameTitle ?? Path.GetFileNameWithoutExtension(localEpisode.Path),
                        SeriesTitle = localEpisode.Series?.Title,
                        Quality = parsedRom?.Quality ?? new Qualities.QualityModel(Qualities.Quality.Unknown),
                        Languages = LanguageParser.ParseLanguages(Path.GetFileName(localEpisode.Path)),
                        FullSeason = false,
                        EpisodeNumbers = Array.Empty<int>()
                    };
                }

                localEpisode.FileEpisodeInfo = fileEpisodeInfo;
                localEpisode.Size = DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(localEpisode.Path)) && File.Exists(localEpisode.Path)
                    ? DiscSheetHelper.GetEffectiveFileSize(localEpisode.Path)
                    : _diskProvider.GetFileSize(localEpisode.Path);
                localEpisode.ReleaseType = localEpisode.DownloadClientEpisodeInfo?.ReleaseType ??
                                           localEpisode.FolderEpisodeInfo?.ReleaseType ??
                                           localEpisode.FileEpisodeInfo?.ReleaseType ??
                                           ReleaseType.Unknown;

                _aggregationService.Augment(localEpisode, downloadClientItem);
                _unmanagedDiskScanner?.VerifyAndEnrichLocalEpisode(localEpisode);

                if (!otherFiles && localEpisode.Episodes.Empty() && trackedDownload?.RemoteEpisode?.Episodes?.Any() == true)
                {
                    localEpisode.Episodes = trackedDownload.RemoteEpisode.Episodes;
                }

                if (localEpisode.Episodes != null && localEpisode.Episodes.Count > 1)
                {
                    NarrowToSingleRegion(localEpisode);
                }

                if (localEpisode.Episodes.Empty())
                {
                    if (IsPartialSeason(localEpisode))
                    {
                        decision = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.PartialRegion, "Partial region packs are not supported"));
                    }
                    else if (IsSeasonExtra(localEpisode))
                    {
                        decision = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.RegionExtra, "Extras are not supported"));
                    }
                    else if (isRom && !localEpisode.RomHashVerified)
                    {
                        var hashSpec = _specifications?.OfType<Specifications.VerifiedRomHashSpecification>().FirstOrDefault();
                        var hashRejection = hashSpec != null ? EvaluateSpec(hashSpec, localEpisode, downloadClientItem) : null;
                        decision = hashRejection != null
                            ? new ImportDecision(localEpisode, hashRejection)
                            : new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.InvalidRegionOrGame, "Invalid region or game"));
                    }
                    else
                    {
                        decision = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.InvalidRegionOrGame, "Invalid region or game"));
                    }
                }
                else
                {
                    if (downloadClientItem?.DownloadId.IsNotNullOrWhiteSpace() == true)
                    {
                        trackedDownload ??= _trackedDownloadService.Find(downloadClientItem.DownloadId);

                        if (trackedDownload?.RemoteEpisode?.Release?.IndexerFlags != null)
                        {
                            localEpisode.IndexerFlags = trackedDownload.RemoteEpisode.Release.IndexerFlags;
                        }
                    }

                    _formatCalculator.UpdateEpisodeCustomFormats(localEpisode);

                    decision = GetDecision(localEpisode, downloadClientItem);
                }
            }
            catch (AugmentingFailedException)
            {
                decision = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.UnableToParse, "Unable to parse file"));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Couldn't import file. {0}", localEpisode.Path);

                decision = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.Error, "Unexpected error processing file"));
            }

            if (decision == null)
            {
                _logger.Error("Unable to make a decision on {0}", localEpisode.Path);
            }
            else if (decision.Rejections.Any())
            {
                _logger.Debug("File rejected for the following reasons: {0}", string.Join(", ", decision.Rejections));
            }
            else
            {
                _logger.Debug("File accepted");
            }

            return decision;
        }

        private ImportRejection EvaluateSpec(IImportDecisionEngineSpecification spec, LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            try
            {
                var result = spec.IsSatisfiedBy(localEpisode, downloadClientItem);

                if (!result.Accepted)
                {
                    return new ImportRejection(result.Reason, result.Message);
                }
            }
            catch (Exception e)
            {
                _logger.Error(e, "Couldn't evaluate decision on {0}", localEpisode.Path);
                return new ImportRejection(ImportRejectionReason.DecisionError, $"{spec.GetType().Name}: {e.Message}");
            }

            return null;
        }

        private int GetNonSampleVideoFileCount(List<string> videoFiles, Platform series, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo)
        {
            var isPossibleSpecialEpisode = downloadClientItemInfo?.IsPossibleSpecialEpisode ?? false;

            // If we might already have a special, don't try to get it from the folder info.
            isPossibleSpecialEpisode = isPossibleSpecialEpisode || (folderInfo?.IsPossibleSpecialEpisode ?? false);

            return videoFiles.Count(file =>
            {
                if (MediaFileExtensions.RomExtensions.Contains(Path.GetExtension(file)))
                {
                    return true;
                }

                var sample = _detectSample.IsSample(series, file, isPossibleSpecialEpisode);

                if (sample == DetectSampleResult.Sample)
                {
                    return false;
                }

                return true;
            });
        }

        private bool IsPartialSeason(LocalEpisode localEpisode)
        {
            var downloadClientEpisodeInfo = localEpisode.DownloadClientEpisodeInfo;
            var folderEpisodeInfo = localEpisode.FolderEpisodeInfo;
            var fileEpisodeInfo = localEpisode.FileEpisodeInfo;

            if (downloadClientEpisodeInfo != null && downloadClientEpisodeInfo.IsPartialSeason)
            {
                return true;
            }

            if (folderEpisodeInfo != null && folderEpisodeInfo.IsPartialSeason)
            {
                return true;
            }

            if (fileEpisodeInfo != null && fileEpisodeInfo.IsPartialSeason)
            {
                return true;
            }

            return false;
        }

        private bool IsSeasonExtra(LocalEpisode localEpisode)
        {
            var downloadClientEpisodeInfo = localEpisode.DownloadClientEpisodeInfo;
            var folderEpisodeInfo = localEpisode.FolderEpisodeInfo;
            var fileEpisodeInfo = localEpisode.FileEpisodeInfo;

            if (downloadClientEpisodeInfo != null && downloadClientEpisodeInfo.IsSeasonExtra)
            {
                return true;
            }

            if (folderEpisodeInfo != null && folderEpisodeInfo.IsSeasonExtra)
            {
                return true;
            }

            if (fileEpisodeInfo != null && fileEpisodeInfo.IsSeasonExtra)
            {
                return true;
            }

            return false;
        }

        private void NarrowToSingleRegion(LocalEpisode localEpisode)
        {
            var distinctRegions = localEpisode.Episodes.Select(e => e.SeasonNumber).Distinct().ToList();
            if (distinctRegions.Count <= 1)
            {
                return;
            }

            int selectedRegion;
            var parsedRom = localEpisode.Path.IsNotNullOrWhiteSpace()
                ? RomParser.ParseRomName(Path.GetFileName(localEpisode.Path))
                : null;

            if (parsedRom?.Regions?.Any() == true)
            {
                var explicitRegions = parsedRom.Regions
                    .Select(RegionHelper.GetRegionNumber)
                    .Where(distinctRegions.Contains)
                    .ToList();

                if (explicitRegions.Any())
                {
                    selectedRegion = explicitRegions.First();
                    localEpisode.Episodes = localEpisode.Episodes.Where(e => e.SeasonNumber == selectedRegion).ToList();
                    _logger.Debug("Narrowed multi-region matches ({0}) for {1} to region {2}", string.Join(", ", distinctRegions), localEpisode.Path, selectedRegion);
                    return;
                }
            }

            if (localEpisode.FileEpisodeInfo?.SeasonNumber is int fileSeason && distinctRegions.Contains(fileSeason))
            {
                selectedRegion = fileSeason;
            }
            else
            {
                selectedRegion = localEpisode.Episodes
                    .GroupBy(e => e.SeasonNumber)
                    .OrderByDescending(g => g.Any(e => e.Monitored))
                    .ThenByDescending(g => g.Key > 0)
                    .ThenBy(g => g.Key)
                    .First()
                    .Key;
            }

            localEpisode.Episodes = localEpisode.Episodes.Where(e => e.SeasonNumber == selectedRegion).ToList();
            _logger.Debug("Narrowed multi-region matches ({0}) for {1} to region {2}", string.Join(", ", distinctRegions), localEpisode.Path, selectedRegion);
        }
    }
}
