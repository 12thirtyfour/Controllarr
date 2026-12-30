using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Controllarr.Core.MetadataSource.Game
{
    public class ScraperRateLimitService : IScraperRateLimitService
    {
        internal static ScraperRateLimitService DefaultInstance { get; } = new ScraperRateLimitService();

        private readonly ConcurrentDictionary<string, Queue<DateTime>> _requestWindows =
            new ConcurrentDictionary<string, Queue<DateTime>>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, DateTime> _cooldownUntil =
            new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, string> _cooldownReason =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, string> _quotaSummary =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, int> _dynamicRequestsPerMinute =
            new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int GetEffectiveMaxRequestsPerMinute(string scraperId)
        {
            if (!string.IsNullOrWhiteSpace(scraperId) &&
                _dynamicRequestsPerMinute.TryGetValue(scraperId, out var dynamicCap) &&
                dynamicCap > 0)
            {
                return dynamicCap;
            }

            if (string.Equals(scraperId, "screenscraper", StringComparison.OrdinalIgnoreCase))
            {
                return 50;
            }

            if (string.Equals(scraperId, "igdb", StringComparison.OrdinalIgnoreCase))
            {
                return 240;
            }

            if (string.Equals(scraperId, "thegamesdb", StringComparison.OrdinalIgnoreCase))
            {
                return 120;
            }

            if (string.Equals(scraperId, "libretro_launchbox", StringComparison.OrdinalIgnoreCase))
            {
                return 300;
            }

            return 60;
        }

        public TimeSpan? GetRemainingCooldown(string scraperId)
        {
            if (string.IsNullOrWhiteSpace(scraperId) ||
                !_cooldownUntil.TryGetValue(scraperId, out var cooldownUntil))
            {
                return null;
            }

            var remaining = cooldownUntil - DateTime.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : null;
        }

        public bool TryAcquireRateLimitSlot(string scraperId)
        {
            var now = DateTime.UtcNow;
            if (_cooldownUntil.TryGetValue(scraperId, out var cooldownUntil) && now < cooldownUntil)
            {
                return false;
            }

            var cap = Math.Max(5, GetEffectiveMaxRequestsPerMinute(scraperId));
            var queue = _requestWindows.GetOrAdd(scraperId, _ => new Queue<DateTime>());

            lock (queue)
            {
                while (queue.Count > 0 && (now - queue.Peek()).TotalSeconds >= 60)
                {
                    queue.Dequeue();
                }

                if (queue.Count >= cap)
                {
                    return false;
                }

                queue.Enqueue(now);
                return true;
            }
        }

        public void PopulateScraperRuntimeStatus(List<MetadataScraperConfigModel> scrapers)
        {
            if (scrapers == null)
            {
                return;
            }

            foreach (var scraper in scrapers)
            {
                var remaining = GetRemainingCooldown(scraper.Id);
                if (remaining.HasValue && remaining.Value > TimeSpan.Zero)
                {
                    scraper.CooldownRemainingSeconds = (int)Math.Ceiling(remaining.Value.TotalSeconds);
                    scraper.CooldownReason = _cooldownReason.TryGetValue(scraper.Id, out var reason)
                        ? reason
                        : string.Empty;
                }
                else
                {
                    scraper.CooldownRemainingSeconds = 0;
                    scraper.CooldownReason = string.Empty;
                }

                scraper.QuotaSummary = _quotaSummary.TryGetValue(scraper.Id, out var quota)
                    ? quota
                    : string.Empty;
            }
        }

        public void RegisterScraperCooldown(string scraperId, TimeSpan duration, string reason = null)
        {
            _cooldownUntil[scraperId] = DateTime.UtcNow.Add(duration);
            if (!string.IsNullOrWhiteSpace(reason))
            {
                _cooldownReason[scraperId] = reason;
            }
        }

        public void SetDynamicRequestsPerMinute(string scraperId, int requestsPerMinute)
        {
            if (!string.IsNullOrWhiteSpace(scraperId))
            {
                _dynamicRequestsPerMinute[scraperId] = Math.Clamp(requestsPerMinute, 5, 1000);
            }
        }

        public void SetQuotaSummary(string scraperId, string quotaSummary)
        {
            if (!string.IsNullOrWhiteSpace(scraperId))
            {
                _quotaSummary[scraperId] = quotaSummary ?? string.Empty;
            }
        }

        public string GetQuotaSummary(string scraperId)
        {
            if (string.IsNullOrWhiteSpace(scraperId))
            {
                return string.Empty;
            }

            return _quotaSummary.TryGetValue(scraperId, out var quota) ? quota : string.Empty;
        }

        public void ClearCooldowns()
        {
            _cooldownUntil.Clear();
            _cooldownReason.Clear();
        }

        public void ResetAll()
        {
            _cooldownUntil.Clear();
            _cooldownReason.Clear();
            _quotaSummary.Clear();
            _requestWindows.Clear();
            _dynamicRequestsPerMinute.Clear();
        }
    }
}
