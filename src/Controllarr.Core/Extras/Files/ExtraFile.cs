using System;
using Controllarr.Core.Datastore;

namespace Controllarr.Core.Extras.Files
{
    public abstract class ExtraFile : ModelBase
    {
        public int PlatformId { get; set; }
        public int? RomFileId { get; set; }
        public int? RegionNumber { get; set; }
        public string RelativePath { get; set; }
        public DateTime Added { get; set; }
        public DateTime LastUpdated { get; set; }
        public string Extension { get; set; }

        public override string ToString()
        {
            return $"[{Id}] {RelativePath}";
        }
    }
}
