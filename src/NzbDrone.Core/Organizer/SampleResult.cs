using System.Collections.Generic;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.Organizer
{
    public class SampleResult
    {
        public string FileName { get; set; }
        public Platform Series { get; set; }
        public List<Game> Episodes { get; set; }
        public RomFile EpisodeFile { get; set; }
    }
}
