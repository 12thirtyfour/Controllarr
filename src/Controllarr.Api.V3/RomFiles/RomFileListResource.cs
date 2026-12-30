using System.Collections.Generic;
using Controllarr.Core.Languages;
using Controllarr.Core.Qualities;

namespace Controllarr.Api.V3.RomFiles
{
    public class RomFileListResource
    {
        public List<int> EpisodeFileIds { get; set; }
        public List<Language> Languages { get; set; }
        public QualityModel Quality { get; set; }
        public string SceneName { get; set; }
        public string ReleaseGroup { get; set; }
    }

    public class EpisodeFileListResource : RomFileListResource
    {
    }
}
