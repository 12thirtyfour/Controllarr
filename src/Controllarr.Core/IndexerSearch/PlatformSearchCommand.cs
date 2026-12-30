using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.IndexerSearch
{
    public class PlatformSearchCommand : Command
    {
        public int PlatformId { get; set; }
        public bool SearchCollectionFirst { get; set; }

        public override bool SendUpdatesToClient => true;

        public PlatformSearchCommand()
        {
        }

        public PlatformSearchCommand(int platformId)
        {
            PlatformId = platformId;
        }
    }
}
