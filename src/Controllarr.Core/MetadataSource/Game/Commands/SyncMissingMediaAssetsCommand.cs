using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MetadataSource.Game.Commands
{
    public class SyncMissingMediaAssetsCommand : Command
    {
        public int? PlatformId { get; set; }

        public override bool SendUpdatesToClient => true;

        public override bool RequiresDiskAccess => true;
    }
}
