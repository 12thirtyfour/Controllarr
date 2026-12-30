using System.Collections.Generic;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class ConvertPlatformCompressionCommand : Command
    {
        public int PlatformId { get; set; }

        public List<int> RomFileIds { get; set; }

        public override bool SendUpdatesToClient => true;
    }
}
