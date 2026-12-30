using Controllarr.Core.Platforms;

namespace Controllarr.Core.Parser.Model
{
    public class FindPlatformResult
    {
        public Platform Series { get; set; }
        public PlatformMatchType MatchType { get; set; }

        public FindPlatformResult(Platform series, PlatformMatchType matchType)
        {
            Series = series;
            MatchType = matchType;
        }
    }

    public enum PlatformMatchType
    {
        Unknown = 0,
        Title = 1,
        Alias = 2,
        Id = 3
    }
}
