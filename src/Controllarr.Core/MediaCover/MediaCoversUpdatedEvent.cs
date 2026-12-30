using Controllarr.Common.Messaging;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaCover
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
