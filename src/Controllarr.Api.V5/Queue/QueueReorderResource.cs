using Controllarr.Core.Download;

namespace Controllarr.Api.V5.Queue;

public class QueueReorderResource
{
    public List<int> Ids { get; set; } = [];
    public QueueReorderAction Action { get; set; }
}
