using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Platforms.Commands
{
    public class MovePlatformCommand : Command
    {
        public int PlatformId { get; set; }
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool RequiresDiskAccess => true;
    }
}
