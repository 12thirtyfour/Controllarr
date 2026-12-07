using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Platforms.Commands;
using NzbDrone.Core.Platforms.Events;

namespace NzbDrone.Core.Platforms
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
