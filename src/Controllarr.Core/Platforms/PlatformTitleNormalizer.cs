using System;
using System.Collections.Generic;

namespace Controllarr.Core.Platforms
{
    public static class PlatformTitleNormalizer
    {
        private static readonly Dictionary<int, string> PreComputedTitles = new()
        {
            { 1003, "nintendo super entertainment system" },
            { 281588, "a to z" },
        };

        public static string Normalize(string title, int catalogId)
        {
            if (PreComputedTitles.TryGetValue(catalogId, out var value))
            {
                return value;
            }

            if (string.Equals(title?.Trim(), "Super Nintendo Entertainment System", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(title?.Trim(), "Super Nintendo", StringComparison.OrdinalIgnoreCase))
            {
                return "nintendo super entertainment system";
            }

            return Parser.Parser.NormalizeTitle(title).ToLower();
        }
    }

    public static class SeriesTitleNormalizer
    {
        public static string Normalize(string title, int catalogId) => PlatformTitleNormalizer.Normalize(title, catalogId);
    }
}
