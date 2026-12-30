using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.MediaFiles.Commands
{
    public class RescanPlatformCommand : Command
    {
        public int? SeriesId { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool IsLibraryRefreshOrScan => true;

        public RescanPlatformCommand()
        {
        }

        public RescanPlatformCommand(int seriesId)
        {
            SeriesId = seriesId;
        }
    }
}
