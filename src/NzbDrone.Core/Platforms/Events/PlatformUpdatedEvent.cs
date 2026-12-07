using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Platforms.Events
{
    public class PlatformUpdatedEvent : IEvent
    {
        public Series Series { get; private set; }

        public PlatformUpdatedEvent(Series series)
        {
            Series = series;
        }
    }
}
