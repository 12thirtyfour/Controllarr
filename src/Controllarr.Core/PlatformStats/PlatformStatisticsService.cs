using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.PlatformStats
{
    public interface IPlatformStatisticsService
    {
        List<SeriesStatistics> SeriesStatistics();
        SeriesStatistics SeriesStatistics(int platformId, int qualityProfileId);
    }

    public interface ISeriesStatisticsService : IPlatformStatisticsService
    {
    }

    public class PlatformStatisticsService : ISeriesStatisticsService
    {
        private readonly IPlatformStatisticsRepository _platformStatisticsRepository;
        private readonly IPlatformService _seriesService;
        private readonly IQualityProfileService _qualityProfileService;

        public PlatformStatisticsService(IPlatformStatisticsRepository platformStatisticsRepository,
                                       IPlatformService seriesService,
                                       IQualityProfileService qualityProfileService)
        {
            _platformStatisticsRepository = platformStatisticsRepository;
            _seriesService = seriesService;
            _qualityProfileService = qualityProfileService;
        }

        public List<SeriesStatistics> SeriesStatistics()
        {
            var seasonStatistics = _platformStatisticsRepository.SeriesStatistics();
            var seriesProfiles = _seriesService.GetAllSeriesQualityProfiles();
            var profiles = _qualityProfileService.All().ToDictionary(p => p.Id);

            return seasonStatistics
                .GroupBy(s => s.PlatformId)
                .Select(s =>
                {
                    var profileId = seriesProfiles.GetValueOrDefault(s.Key);
                    profiles.TryGetValue(profileId, out var profile);
                    return MapSeriesStatistics(s.ToList(), profile);
                })
                .ToList();
        }

        public SeriesStatistics SeriesStatistics(int platformId, int qualityProfileId)
        {
            var stats = _platformStatisticsRepository.SeriesStatistics(platformId);

            if (stats == null || stats.Count == 0)
            {
                return new SeriesStatistics();
            }

            var profile = _qualityProfileService.Get(qualityProfileId);

            return MapSeriesStatistics(stats, profile);
        }

        private SeriesStatistics MapSeriesStatistics(List<SeasonStatistics> seasonStatistics, QualityProfile profile)
        {
            var romStatistics = seasonStatistics.Where(s => s.RegionNumber != 99).ToList();

            var seriesStatistics = new SeriesStatistics
            {
                SeasonStatistics = seasonStatistics,
                RegionStatistics = seasonStatistics,
                PlatformId = seasonStatistics.First().PlatformId,
                RomFileCount = romStatistics.Sum(s => s.RomFileCount),
                GameCount = romStatistics.Sum(s => s.GameCount),
                TotalGameCount = romStatistics.Sum(s => s.TotalGameCount),
                MonitoredGameCount = romStatistics.Sum(s => s.MonitoredGameCount),
                SizeOnDisk = seasonStatistics.Sum(s => s.SizeOnDisk),
                ReleaseGroups = seasonStatistics.SelectMany(s => s.ReleaseGroups).Distinct().ToList(),
                ReleaseTypes = seasonStatistics.SelectMany(s => s.ReleaseTypes).Distinct().OrderBy(s => s).ToList(),
                EpisodeFileQualities = SortQualities(seasonStatistics.SelectMany(s => s.EpisodeFileQualities).Distinct().ToList(), profile)
            };

            var nextRelease = seasonStatistics.Where(s => s.NextRelease != null).MinBy(s => s.NextRelease);
            var previousRelease = seasonStatistics.Where(s => s.PreviousRelease != null).MaxBy(s => s.PreviousRelease);
            var lastReleased = seasonStatistics.Where(s => s.RegionNumber > 0 && s.LastReleased != null).MaxBy(s => s.LastReleased);

            seriesStatistics.NextRelease = nextRelease?.NextRelease;
            seriesStatistics.PreviousRelease = previousRelease?.PreviousRelease;
            seriesStatistics.LastReleased = lastReleased?.LastReleased;

            return seriesStatistics;
        }

        private static List<Quality> SortQualities(List<Quality> qualities, QualityProfile profile)
        {
            if (profile == null)
            {
                return qualities;
            }

            return qualities.OrderBy(q => profile.GetIndex(q.Id).Index).ToList();
        }
    }

    public class SeriesStatisticsService : PlatformStatisticsService
    {
        public SeriesStatisticsService(IPlatformStatisticsRepository platformStatisticsRepository,
                                       IPlatformService seriesService,
                                       IQualityProfileService qualityProfileService)
            : base(platformStatisticsRepository, seriesService, qualityProfileService)
        {
        }
    }
}
