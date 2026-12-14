using System.Collections.Generic;
using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.MediaFiles.Commands
{
    public class ConvertPlatformCompressionCommand : Command
    {
        public int PlatformId { get; set; }

        public List<int> RomFileIds { get; set; }

        public override bool SendUpdatesToClient => true;
    }
}
