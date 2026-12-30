using Controllarr.Common.Messaging;

namespace Controllarr.Core.Profiles.Qualities;

public class QualityProfileUpdatedEvent(int id) : IEvent
{
    public int Id { get; private set; } = id;
}
