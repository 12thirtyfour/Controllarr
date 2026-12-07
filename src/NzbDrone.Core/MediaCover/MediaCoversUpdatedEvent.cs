using NzbDrone.Common.Messaging;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaCover
{
    public class MediaCoversUpdatedEvent : IEvent
    {
        public Platform Series { get; set; }
        public bool Updated { get; set; }

        public MediaCoversUpdatedEvent(Platform series, bool updated)
        {
            Series = series;
            Updated = updated;
        }
    }
}
