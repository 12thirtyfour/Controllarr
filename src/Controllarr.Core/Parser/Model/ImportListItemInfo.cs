using System;
using System.Collections.Generic;
using Controllarr.Core.Datastore;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Parser.Model
{
    public class ImportListItemInfo : ModelBase
    {
        public ImportListItemInfo()
        {
            Seasons = new List<Region>();
        }

        public int ImportListId { get; set; }
        public string ImportList { get; set; }
        public string Title { get; set; }
        public int Year { get; set; }
        public int CatalogId { get; set; }
        public int TmdbId { get; set; }
        public int MalId { get; set; }
        public int AniListId { get; set; }
        public DateTime ReleaseDate { get; set; }
        public List<Region> Seasons { get; set; }

        public override string ToString()
        {
            return string.Format("[{0}] {1}", ReleaseDate, Title);
        }
    }
}
