using System.Collections.Generic;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class RenamePlatformCommand : Command
    {
        public List<int> SeriesIds { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool RequiresDiskAccess => true;

        public RenamePlatformCommand()
        {
            SeriesIds = new List<int>();
        }
    }
}
