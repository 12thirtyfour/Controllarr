using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformAddCompletedEvent : IEvent
    {
        public Platform Series { get; private set; }

        public PlatformAddCompletedEvent(Platform series)
        {
            Series = series;
        }
    }
}
