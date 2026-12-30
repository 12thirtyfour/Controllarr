using System;
using System.Collections.Generic;
using Controllarr.Core.Datastore;
using Controllarr.Core.Indexers;
using Controllarr.Core.Languages;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Blocklisting
{
    public class Blocklist : ModelBase
    {
        public int PlatformId { get; set; }
        public Platform Platform { get; set; }
        public List<int> GameIds { get; set; }
        public string SourceTitle { get; set; }
        public QualityModel Quality { get; set; }
        public DateTime Date { get; set; }
        public DateTime? PublishedDate { get; set; }
        public long? Size { get; set; }
        public DownloadProtocol Protocol { get; set; }
        public string Indexer { get; set; }
        public IndexerFlags IndexerFlags { get; set; }
        public ReleaseType ReleaseType { get; set; }
        public string Message { get; set; }
        public string Source { get; set; }
        public string TorrentInfoHash { get; set; }
        public List<Language> Languages { get; set; }
    }
}
