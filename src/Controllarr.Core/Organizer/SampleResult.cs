using System.Collections.Generic;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Organizer
{
    public class SampleResult
    {
        public string FileName { get; set; }
        public Platform Series { get; set; }
        public List<Game> Episodes { get; set; }
        public RomFile EpisodeFile { get; set; }
    }
}
