using System.Collections.Generic;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.MediaFiles.Commands
{
    public class SmartLibraryImportCommand : Command
    {
        public string JobId { get; set; } = string.Empty;
        public string FolderPath { get; set; } = string.Empty;
        public string RootFolderPath { get; set; } = string.Empty;
        public SmartImportMode Mode { get; set; } = SmartImportMode.Move;
        public bool AutoAddMissingPlatforms { get; set; } = true;
        public bool DryRun { get; set; }
        public string ScanId { get; set; } = string.Empty;
        public List<string> FilePaths { get; set; } = new List<string>();

        public override bool SendUpdatesToClient => true;
        public override bool RequiresDiskAccess => true;
        public override bool IsLongRunning => true;
    }
}
