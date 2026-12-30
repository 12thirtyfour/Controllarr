using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.IndexerSearch
{
    public class PlatformCollectionSearchCommand : Command
    {
        public int PlatformId { get; set; }

        public override bool SendUpdatesToClient => true;
    }
}
