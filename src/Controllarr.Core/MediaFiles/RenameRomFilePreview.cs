using System.Collections.Generic;

namespace Controllarr.Core.MediaFiles
{
    public class RenameRomFilePreview
    {
        public int PlatformId { get; set; }
        public int RegionNumber { get; set; }
        public List<int> GameNumbers { get; set; }
        public int RomFileId { get; set; }
        public string ExistingPath { get; set; }
        public string NewPath { get; set; }
    }
}
