using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.IndexerSearch
{
    public class RegionSearchCommand : Command
    {
        public int PlatformId { get; set; }
        public int RegionNumber { get; set; }

        public override bool SendUpdatesToClient => true;
    }
}
