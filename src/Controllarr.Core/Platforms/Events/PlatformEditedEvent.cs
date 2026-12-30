using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformEditedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public Platform OldSeries { get; private set; }
        public bool EpisodesChanged { get; private set; }

        public PlatformEditedEvent(Platform series, Platform oldSeries, bool episodesChanged = false)
        {
            Series = series;
            OldSeries = oldSeries;
            EpisodesChanged = episodesChanged;
        }
    }
}
