using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Localization;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;

namespace Controllarr.Core.HealthCheck.Checks
{
    [CheckOn(typeof(PlatformUpdatedEvent))]
    [CheckOn(typeof(PlatformDeletedEvent))]
    [CheckOn(typeof(PlatformRefreshCompleteEvent))]
    public class RemovedPlatformCheck : HealthCheckBase, ICheckOnCondition<PlatformUpdatedEvent>, ICheckOnCondition<PlatformDeletedEvent>
    {
        private readonly IPlatformService _seriesService;

        public RemovedPlatformCheck(IPlatformService seriesService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _seriesService = seriesService;
        }

        public override HealthCheck Check()
        {
            var deletedSeries = _seriesService.GetAllSeries().Where(v => v.Status == SeriesStatusType.Deleted).ToList();

            if (deletedSeries.Empty())
            {
                return new HealthCheck(GetType());
            }

            var seriesText = deletedSeries.Select(s => $"{s.Title} (catalogId {s.CatalogId})").Join(", ");

            if (deletedSeries.Count == 1)
            {
                return new HealthCheck(GetType(),
                    HealthCheckResult.Error,
                    HealthCheckReason.RemovedSeriesSingle,
                    _localizationService.GetLocalizedString("RemovedPlatformSingleRemovedHealthCheckMessage", new Dictionary<string, object>
                    {
                        { "series", seriesText }
                    }),
                    "#platform-removed-from-catalog");
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Error,
                HealthCheckReason.RemovedSeriesMultiple,
                _localizationService.GetLocalizedString("RemovedPlatformMultipleRemovedHealthCheckMessage", new Dictionary<string, object>
                {
                    { "series", seriesText }
                }),
                "#platform-removed-from-catalog");
        }

        public bool ShouldCheckOnEvent(PlatformDeletedEvent deletedEvent)
        {
            return deletedEvent.Series.Any(s => s.Status == SeriesStatusType.Deleted);
        }

        public bool ShouldCheckOnEvent(PlatformUpdatedEvent updatedEvent)
        {
            return updatedEvent.Series.Status == SeriesStatusType.Deleted;
        }
    }
}
