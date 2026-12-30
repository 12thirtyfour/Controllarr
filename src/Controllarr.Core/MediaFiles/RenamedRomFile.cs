namespace Controllarr.Core.MediaFiles
{
    public class RenamedRomFile
    {
        public RomFile EpisodeFile { get; set; }
        public string PreviousPath { get; set; }
        public string PreviousRelativePath { get; set; }
    }
}
