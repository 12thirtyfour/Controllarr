using Controllarr.Core.Download.TrackedDownloads;

namespace Controllarr.Core.MediaFiles.GameImport.Manual
{
    public class ManuallyImportedFile
    {
        public TrackedDownload TrackedDownload { get; set; }
        public ImportResult ImportResult { get; set; }
    }
}
