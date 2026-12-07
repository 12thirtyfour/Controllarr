using System;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Platforms
{
    public interface ICheckIfPlatformShouldBeRefreshed
    {
        bool ShouldRefresh(Platform series);
    }

    public interface ICheckIfSeriesShouldBeRefreshed : ICheckIfPlatformShouldBeRefreshed
    {
    }

    public class ShouldRefreshPlatform : ICheckIfSeriesShouldBeRefreshed
    {
        private readonly IEpisodeService _episodeService;
        private readonly Logger _logger;

        public ShouldRefreshPlatform(IEpisodeService episodeService, Logger logger)
        {
            _episodeService = episodeService;
            _logger = logger;
        }

        public bool ShouldRefresh(Platform series)
        {
            try
            {
                if (series.LastInfoSync < DateTime.UtcNow.AddDays(-30))
                {
                    _logger.Trace("Series {0} last updated more than 30 days ago, should refresh.", series.Title);
                    return true;
                }

                var episodes = _episodeService.GetEpisodeBySeries(series.Id);

                var atLeastOneAiredEpisodeWithoutTitle = episodes.Any(e =>
                    e.RegionNumber > 0 &&
                    e.ReleaseDateUtc.HasValue && e.ReleaseDateUtc.Value.Before(DateTime.UtcNow) &&
                    e.Title.Equals("TBA", StringComparison.Ordinal));

                if (atLeastOneAiredEpisodeWithoutTitle)
                {
                    _logger.Trace("Series {0} with at least one aired episode with TBA title, should refresh.",
                        series.Title);
                    return true;
                }

                if (series.LastInfoSync >= DateTime.UtcNow.AddHours(-6))
                {
                    _logger.Trace("Series {0} last updated less than 6 hours ago, should not be refreshed.",
                        series.Title);
                    return false;
                }

                if (series.Status != SeriesStatusType.Ended)
                {
                    _logger.Trace("Series {0} is not ended, should refresh.", series.Title);
                    return true;
                }

                var lastEpisode = episodes.MaxBy(e => e.ReleaseDateUtc);

                if (lastEpisode != null && lastEpisode.ReleaseDateUtc > DateTime.UtcNow.AddDays(-30))
                {
                    _logger.Trace("Last episode in {0} aired less than 30 days ago, should refresh.", series.Title);
                    return true;
                }

                _logger.Trace("Series {0} ended long ago, should not be refreshed.", series.Title);
                return false;
            }
            catch (Exception e)
            {
                _logger.Error(e, "Unable to determine if series should refresh, will try to refresh.");
                return true;
            }
        }
    }

    public class ShouldRefreshSeries : ShouldRefreshPlatform
    {
        public ShouldRefreshSeries(IEpisodeService episodeService, Logger logger)
            : base(episodeService, logger)
        {
        }
    }
}
