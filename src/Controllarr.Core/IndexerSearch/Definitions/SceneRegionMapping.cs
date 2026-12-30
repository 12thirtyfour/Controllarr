using System.Collections.Generic;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.IndexerSearch.Definitions
{
    public class SceneRegionMapping
    {
        public List<Game> Episodes { get; set; }
        public SceneGameMapping EpisodeMapping { get; set; }
        public SearchMode SearchMode { get; set; }
        public List<string> SceneTitles { get; set; }
        public List<string> SeasonSceneTitles { get; set; }
        public int RegionNumber { get; set; }

        public override int GetHashCode()
        {
            return SearchMode.GetHashCode() ^ RegionNumber.GetHashCode();
        }

        public override bool Equals(object obj)
        {
            var other = obj as SceneRegionMapping;

            if (object.ReferenceEquals(other, null))
            {
                return false;
            }

            return RegionNumber == other.RegionNumber && SearchMode == other.SearchMode;
        }
    }

    public class SceneSeasonMapping : SceneRegionMapping
    {
    }
}
