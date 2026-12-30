using Controllarr.Common.Messaging;

namespace Controllarr.Core.MediaFiles.Events
{
    public class RomFileAddedEvent : IEvent
    {
        public RomFile RomFile { get; private set; }

        public RomFileAddedEvent(RomFile romFile)
        {
            RomFile = romFile;
        }
    }
}
