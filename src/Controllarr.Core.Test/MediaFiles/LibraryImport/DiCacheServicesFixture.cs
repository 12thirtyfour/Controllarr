using System;
using System.Collections.Generic;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.MetadataSource.Game;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.LibraryImport
{
    [TestFixture]
    public class DiCacheServicesFixture
    {
        [Test]
        public void file_hash_cache_service_instances_should_be_isolated()
        {
            var cacheA = new FileHashCacheService();
            var cacheB = new FileHashCacheService();

            var path = @"C:\roms\test-game.sfc";
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["crc32"] = "12345678",
                ["sha1"] = "abcdef1234567890"
            };

            cacheA.Set(path, 1024, 999999, includedSha256: false, hashes);

            cacheA.TryGet(path, 1024, 999999, requireSha256: false, out var foundA).Should().BeTrue();
            foundA.Should().ContainKey("crc32").WhoseValue.Should().Be("12345678");

            cacheB.TryGet(path, 1024, 999999, requireSha256: false, out _).Should().BeFalse();
        }

        [Test]
        public void chd_cache_service_instances_should_be_isolated_and_clear_unverified_evicts_injected_hash_cache()
        {
            var hashCacheA = new FileHashCacheService();
            var chdCacheA = new ChdCacheService(fileHashCacheService: hashCacheA);

            var hashCacheB = new FileHashCacheService();
            var chdCacheB = new ChdCacheService(fileHashCacheService: hashCacheB);

            var chdPath = @"C:\roms\psx\game.chd";
            hashCacheA.Set(chdPath, 4096, 123456, includedSha256: false, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["crc32"] = "deadbeef"
            });
            chdCacheA.MarkUnverifiedChd(chdPath, 4096, 123456);

            chdCacheA.IsUnverifiedChdUnchanged(chdPath, 4096, 123456).Should().BeTrue();
            chdCacheB.IsUnverifiedChdUnchanged(chdPath, 4096, 123456).Should().BeFalse();

            chdCacheA.ClearUnverifiedChdCache();

            chdCacheA.IsUnverifiedChdUnchanged(chdPath, 4096, 123456).Should().BeFalse();
            hashCacheA.TryGet(chdPath, 4096, 123456, requireSha256: false, out _).Should().BeFalse();
        }

        [Test]
        public void scraper_rate_limit_service_instances_should_be_isolated()
        {
            var serviceA = new ScraperRateLimitService();
            var serviceB = new ScraperRateLimitService();

            serviceA.RegisterScraperCooldown("igdb", TimeSpan.FromMinutes(5), "Rate limited");
            serviceA.SetDynamicRequestsPerMinute("screenscraper", 180);
            serviceA.SetQuotaSummary("screenscraper", "10 / 1000 today");

            serviceA.GetRemainingCooldown("igdb").Should().NotBeNull();
            serviceA.TryAcquireRateLimitSlot("igdb").Should().BeFalse();
            serviceA.GetEffectiveMaxRequestsPerMinute("screenscraper").Should().Be(180);
            serviceA.GetQuotaSummary("screenscraper").Should().Be("10 / 1000 today");

            serviceB.GetRemainingCooldown("igdb").Should().BeNull();
            serviceB.TryAcquireRateLimitSlot("igdb").Should().BeTrue();
            serviceB.GetEffectiveMaxRequestsPerMinute("screenscraper").Should().Be(50);
            serviceB.GetQuotaSummary("screenscraper").Should().BeEmpty();
        }
    }
}
