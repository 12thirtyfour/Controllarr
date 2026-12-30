using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class RescanPlatformCommand : Command
    {
        public int? PlatformId { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool IsLibraryRefreshOrScan => true;

        public RescanPlatformCommand()
        {
        }

        public RescanPlatformCommand(int platformId)
        {
            PlatformId = platformId;
        }
    }
}
