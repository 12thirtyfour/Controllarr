using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Platforms.Events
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
