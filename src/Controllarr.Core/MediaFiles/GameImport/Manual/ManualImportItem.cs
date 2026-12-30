using System.Collections.Generic;
using Controllarr.Core.Languages;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.MediaFiles.GameImport.Manual
{
    public class ManualImportItem
    {
        public string Path { get; set; }
        public string RelativePath { get; set; }
        public string FolderName { get; set; }
        public string Name { get; set; }
        public long Size { get; set; }
        public Platform Series { get; set; }
        public int? SeasonNumber { get; set; }
        public List<Game> Episodes { get; set; }
        public int? EpisodeFileId { get; set; }
        public QualityModel Quality { get; set; } = new();
        public List<Language> Languages { get; set; } = new();
        public string ReleaseGroup { get; set; }
        public string DownloadId { get; set; }
        public int IndexerFlags { get; set; }
        public ReleaseType ReleaseType { get; set; }
        public IEnumerable<ImportRejection> Rejections { get; set; } = new List<ImportRejection>();

        // Game specific properties
        public Dictionary<string, string> Hashes { get; set; } = new Dictionary<string, string>();
        public bool IsHighConfidenceMatch { get; set; }
        public bool IsDatHashVerified { get; set; }
    }
}
