using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Controllarr.Core.Configuration
{
    public static class HiddenRegionsHelper
    {
        public const int FrontendBiosRegionId = -1;
        public const int BackendBiosRegionId = 99;

        private static readonly HashSet<int> ValidRegionIds = new()
        {
            FrontendBiosRegionId,
            0,
            1,
            2,
            3,
            4,
            5,
            6,
            7,
            8,
            9,
            BackendBiosRegionId
        };

        public static HashSet<int> ParseHiddenRegions(string hiddenRegionsRaw)
        {
            var result = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(hiddenRegionsRaw))
            {
                return result;
            }

            var tokens = hiddenRegionsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                if (!int.TryParse(token.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var regionId))
                {
                    continue;
                }

                if (!ValidRegionIds.Contains(regionId))
                {
                    continue;
                }

                if (regionId == FrontendBiosRegionId || regionId == BackendBiosRegionId)
                {
                    result.Add(FrontendBiosRegionId);
                    result.Add(BackendBiosRegionId);
                }
                else
                {
                    result.Add(regionId);
                }
            }

            return result;
        }

        public static bool IsRegionHidden(string hiddenRegionsRaw, int regionNumber)
        {
            if (string.IsNullOrWhiteSpace(hiddenRegionsRaw))
            {
                return false;
            }

            return ParseHiddenRegions(hiddenRegionsRaw).Contains(regionNumber);
        }

        public static bool IsRegionHidden(IConfigService configService, int regionNumber)
        {
            return configService != null && IsRegionHidden(configService.HiddenRegions, regionNumber);
        }

        public static bool IsBiosHidden(IConfigService configService)
        {
            return IsRegionHidden(configService, BackendBiosRegionId);
        }

        public static string NormalizeHiddenRegionsString(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var canonicalIds = new HashSet<int>();
            var tokens = raw.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                if (!int.TryParse(token.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var regionId))
                {
                    continue;
                }

                if (!ValidRegionIds.Contains(regionId))
                {
                    continue;
                }

                canonicalIds.Add(regionId == BackendBiosRegionId ? FrontendBiosRegionId : regionId);
            }

            if (canonicalIds.Count == 0)
            {
                return string.Empty;
            }

            return string.Join(",", canonicalIds.OrderBy(id => id));
        }
    }
}
