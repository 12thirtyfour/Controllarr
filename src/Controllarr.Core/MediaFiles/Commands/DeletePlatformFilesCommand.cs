using System.Collections.Generic;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class DeletePlatformFilesCommand : Command
    {
        public List<int> PlatformIds { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool RequiresDiskAccess => true;

        public DeletePlatformFilesCommand()
        {
            PlatformIds = new List<int>();
        }
    }
}
