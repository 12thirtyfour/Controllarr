using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformAddedEvent : IEvent
    {
        public Platform Series { get; private set; }

        public PlatformAddedEvent(Platform series)
        {
            Series = series;
        }
    }
}
