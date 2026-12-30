using System.Collections.Generic;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.IndexerSearch.Definitions
{
    public class SceneGameMapping
    {
        public Game Episode { get; set; }
        public SearchMode SearchMode { get; set; }
        public List<string> SceneTitles { get; set; }
        public List<string> SeasonSceneTitles { get; set; }
        public int RegionNumber { get; set; }
        public int GameNumber { get; set; }
        public int? AbsoluteEpisodeNumber { get; set; }

        public override int GetHashCode()
        {
            return SearchMode.GetHashCode() ^ RegionNumber.GetHashCode() ^ GameNumber.GetHashCode();
        }

        public override bool Equals(object obj)
        {
            var other = obj as SceneGameMapping;

            if (object.ReferenceEquals(other, null))
            {
                return false;
            }

            return RegionNumber == other.RegionNumber && GameNumber == other.GameNumber && SearchMode == other.SearchMode;
        }
    }

    public class SceneEpisodeMapping : SceneGameMapping
    {
    }
}
