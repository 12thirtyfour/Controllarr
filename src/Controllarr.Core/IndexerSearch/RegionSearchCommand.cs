using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.IndexerSearch
{
    public class RegionSearchCommand : Command
    {
        public int SeriesId { get; set; }
        public int SeasonNumber { get; set; }

        public override bool SendUpdatesToClient => true;
    }
}
