using System.Collections.Generic;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class DeletePlatformFilesCommand : Command
    {
        public List<int> SeriesIds { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool RequiresDiskAccess => true;

        public DeletePlatformFilesCommand()
        {
            SeriesIds = new List<int>();
        }
    }
}
