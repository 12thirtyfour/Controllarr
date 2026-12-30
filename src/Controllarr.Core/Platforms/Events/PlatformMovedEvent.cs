using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformMovedEvent : IEvent
    {
        public Platform Series { get; set; }
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }

        public PlatformMovedEvent(Platform series, string sourcePath, string destinationPath)
        {
            Series = series;
            SourcePath = sourcePath;
            DestinationPath = destinationPath;
        }
    }
}
