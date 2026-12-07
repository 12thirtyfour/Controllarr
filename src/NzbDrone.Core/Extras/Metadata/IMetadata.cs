using System.Collections.Generic;
using NzbDrone.Core.Extras.Metadata.Files;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.ThingiProvider;

namespace NzbDrone.Core.Extras.Metadata
{
    public interface IMetadata : IProvider
    {
        string GetFilenameAfterMove(Platform series, RomFile episodeFile, MetadataFile metadataFile);
        MetadataFile FindMetadataFile(Platform series, string path);
        MetadataFileResult SeriesMetadata(Platform series, SeriesMetadataReason reason);
        MetadataFileResult EpisodeMetadata(Platform series, RomFile episodeFile);
        List<ImageFileResult> SeriesImages(Platform series);
        List<ImageFileResult> SeasonImages(Platform series, Region season);
        List<ImageFileResult> EpisodeImages(Platform series, RomFile episodeFile);
    }

    public enum SeriesMetadataReason
    {
        Scan,
        EpisodeFolderCreated,
        EpisodesImported
    }
}
