using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.MediaFiles.Commands
{
    public class LibraryIntegrityCheckCommand : Command
    {
        public int? PlatformId { get; set; }

        public override bool SendUpdatesToClient => true;
    }
}
