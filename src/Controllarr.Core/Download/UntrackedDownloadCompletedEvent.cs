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
        public List<RomFile> RomFiles { get; private set; }
        public ParsedGameInfo ParsedGameInfo { get; private set; }
        public string SourcePath { get; private set; }

        public UntrackedDownloadCompletedEvent(Platform series, List<Game> episodes, List<RomFile> romFiles, ParsedGameInfo parsedGameInfo, string sourcePath)
        {
            Series = series;
            Episodes = episodes;
            RomFiles = romFiles;
            ParsedGameInfo = parsedGameInfo;
            SourcePath = sourcePath;
        }
    }
}
