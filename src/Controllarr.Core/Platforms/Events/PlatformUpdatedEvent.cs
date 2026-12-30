using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformUpdatedEvent : IEvent
    {
        public Platform Series { get; private set; }

        public PlatformUpdatedEvent(Platform series)
        {
            Series = series;
        }
    }
}
