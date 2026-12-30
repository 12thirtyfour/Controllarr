using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.Platforms.Events;

namespace Controllarr.Core.Platforms
{
    public class PlatformEditedService : IHandle<PlatformEditedEvent>
    {
        private readonly IManageCommandQueue _commandQueueManager;

        public PlatformEditedService(IManageCommandQueue commandQueueManager)
        {
            _commandQueueManager = commandQueueManager;
        }

        public void Handle(PlatformEditedEvent message)
        {
            if (message.Series.SeriesType != message.OldSeries.SeriesType ||
                message.Series.Language != message.OldSeries.Language ||
                message.Series.SeasonType != message.OldSeries.SeasonType)
            {
                _commandQueueManager.Push(new RefreshPlatformCommand([message.Series.Id], false));
            }
        }
    }
}
