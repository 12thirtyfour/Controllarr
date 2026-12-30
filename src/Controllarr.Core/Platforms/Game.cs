using System;
using System.Collections.Generic;
using Controllarr.Common.Extensions;
using Controllarr.Core.Datastore;
using Controllarr.Core.MediaFiles;

namespace Controllarr.Core.Platforms
{
    public class Game : ModelBase, IComparable
    {
        public Game()
        {
            Images = new List<MediaCover.MediaCover>();
        }

        public const string RELEASE_DATE_FORMAT = "yyyy-MM-dd";

        public int PlatformId { get; set; }
        public int CatalogId { get; set; }
        public int RomFileId { get; set; }
        public int RegionNumber { get; set; }
        public int GameNumber { get; set; }
        public string Title { get; set; }
        public string ReleaseDate { get; set; }
        public DateTime? ReleaseDateUtc { get; set; }
        public string Overview { get; set; }
        public bool Monitored { get; set; }
        public int? AbsoluteGameNumber { get; set; }
        public Ratings Ratings { get; set; }
        public List<MediaCover.MediaCover> Images { get; set; }
        public DateTime? LastSearchTime { get; set; }
        public string FinaleType { get; set; }

        public string PlatformTitle { get; private set; }

        public LazyLoaded<RomFile> RomFile { get; set; }

        public Platform Platform { get; set; }

        public bool HasFile => RomFileId > 0;

        public override string ToString()
        {
            return string.Format("[{0}]{1}", Id, Title.NullSafe());
        }

        public int CompareTo(object obj)
        {
            var other = (Game)obj;

            if (RegionNumber > other.RegionNumber)
            {
                return 1;
            }

            if (RegionNumber < other.RegionNumber)
            {
                return -1;
            }

            if (GameNumber > other.GameNumber)
            {
                return 1;
            }

            if (GameNumber < other.GameNumber)
            {
                return -1;
            }

            return 0;
        }
    }
}
