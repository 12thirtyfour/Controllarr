using System.Collections.Generic;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.IndexerSearch
{
    public class MissingGameSearchCommand : Command
    {
        public int? PlatformId { get; set; }
        public bool Monitored { get; set; }
        public bool SearchCollectionFirst { get; set; }
        public List<int> PlatformIds { get; set; } = [];
        public List<int> QualityProfileIds { get; set; } = [];
        public List<SeriesTypes> SeriesType { get; set; } = [];
        public HashSet<int> SeriesTags { get; set; } = [];

        public override bool SendUpdatesToClient => true;

        public MissingGameSearchCommand()
        {
            Monitored = true;
        }

        public MissingGameSearchCommand(int platformId)
        {
            PlatformId = platformId;
            Monitored = true;
        }
    }
}
