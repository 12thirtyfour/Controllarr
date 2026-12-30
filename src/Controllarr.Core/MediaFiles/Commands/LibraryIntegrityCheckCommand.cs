using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class LibraryIntegrityCheckCommand : Command
    {
        public int? PlatformId { get; set; }

        public override bool SendUpdatesToClient => true;
    }
}
