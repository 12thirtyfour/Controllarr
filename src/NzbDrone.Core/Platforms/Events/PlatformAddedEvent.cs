using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Platforms.Events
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
