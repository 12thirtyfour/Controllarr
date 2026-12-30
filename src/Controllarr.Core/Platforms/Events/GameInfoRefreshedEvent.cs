using System.Collections.Generic;
using System.Collections.ObjectModel;
using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class GameInfoRefreshedEvent : IEvent
    {
        public Platform Series { get; set; }
        public ReadOnlyCollection<Game> Added { get; private set; }
        public ReadOnlyCollection<Game> Updated { get; private set; }
        public ReadOnlyCollection<Game> Removed { get; private set; }

        public GameInfoRefreshedEvent(Platform series, IList<Game> added, IList<Game> updated, IList<Game> removed)
        {
            Series = series;
            Added = new ReadOnlyCollection<Game>(added);
            Updated = new ReadOnlyCollection<Game>(updated);
            Removed = new ReadOnlyCollection<Game>(removed);
        }
    }
}
