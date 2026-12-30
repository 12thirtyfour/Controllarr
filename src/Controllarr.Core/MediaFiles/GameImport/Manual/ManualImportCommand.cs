using System.Collections.Generic;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.GameImport.Manual
{
    public class ManualImportCommand : Command
    {
        public List<ManualImportFile> Files { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool RequiresDiskAccess => true;

        public ImportMode ImportMode { get; set; }
    }
}
