using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class DownloadedGamesScanCommand : Command
    {
        // Properties used by third-party apps, do not modify.
        public string Path { get; set; }
        public string DownloadClientId { get; set; }
        public ImportMode ImportMode { get; set; }
        public override bool RequiresDiskAccess => true;
        public override bool IsLongRunning => true;
    }
}
