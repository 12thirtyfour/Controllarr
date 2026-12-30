using System;
using System.Collections.Generic;

namespace Controllarr.Core.MetadataSource.Game
{
    public interface IScraperRateLimitService
    {
        int GetEffectiveMaxRequestsPerMinute(string scraperId);
        TimeSpan? GetRemainingCooldown(string scraperId);
        bool TryAcquireRateLimitSlot(string scraperId);
        void PopulateScraperRuntimeStatus(List<MetadataScraperConfigModel> scrapers);
        void RegisterScraperCooldown(string scraperId, TimeSpan duration, string reason = null);
        void SetDynamicRequestsPerMinute(string scraperId, int requestsPerMinute);
        void SetQuotaSummary(string scraperId, string quotaSummary);
        string GetQuotaSummary(string scraperId);
        void ClearCooldowns();
        void ResetAll();
    }
}
