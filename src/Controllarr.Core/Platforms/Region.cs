using System.Collections.Generic;
using Controllarr.Core.Datastore;

namespace Controllarr.Core.Platforms
{
    public class Region : IEmbeddedDocument
    {
        public Region()
        {
            Images = new List<MediaCover.MediaCover>();
        }

        public int SeasonNumber { get; set; }
        public int RegionNumber { get => SeasonNumber; set => SeasonNumber = value; }
        public bool Monitored { get; set; }
        public string Title { get; set; }
        public List<MediaCover.MediaCover> Images { get; set; }
    }
}
