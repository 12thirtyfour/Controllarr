namespace Controllarr.Core.MediaFiles
{
    public class DeletedRomFile
    {
        public string RecycleBinPath { get; set; }
        public RomFile EpisodeFile { get; set; }

        public DeletedRomFile(RomFile episodeFile, string recycleBinPath)
        {
            EpisodeFile = episodeFile;
            RecycleBinPath = recycleBinPath;
        }
    }
}
