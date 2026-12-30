using System.Collections.Generic;
using System.Text.Json.Serialization;
using Controllarr.Core.Datastore;

namespace Controllarr.Core.Platforms
{
    public class RegionType : IEmbeddedDocument
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public List<int> SeasonNumbers { get; set; }
        public int EpisodeCount { get; set; }

        [JsonIgnore]
        public static string Official => "official";
    }

    public class SeasonType : RegionType
    {
    }
}
