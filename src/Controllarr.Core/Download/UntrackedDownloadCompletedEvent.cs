using System.Collections.Generic;
using Controllarr.Common.Messaging;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Download
{
    public class UntrackedDownloadCompletedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public List<Game> Episodes { get; private set; }
        public List<RomFile> EpisodeFiles { get; private set; }
        public ParsedGameInfo ParsedEpisodeInfo { get; private set; }
        public string SourcePath { get; private set; }

        public UntrackedDownloadCompletedEvent(Platform series, List<Game> episodes, List<RomFile> episodeFiles, ParsedGameInfo parsedEpisodeInfo, string sourcePath)
        {
            Series = series;
            Episodes = episodes;
            EpisodeFiles = episodeFiles;
            ParsedEpisodeInfo = parsedEpisodeInfo;
            SourcePath = sourcePath;
        }
    }
}
