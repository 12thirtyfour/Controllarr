using NzbDrone.Common.Messaging;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles.Events
{
    public class PlatformScanSkippedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public SeriesScanSkippedReason Reason { get; set; }

        public PlatformScanSkippedEvent(Platform series, SeriesScanSkippedReason reason)
        {
            Series = series;
            Reason = reason;
        }
    }

    public enum SeriesScanSkippedReason
    {
        RootFolderDoesNotExist,
        RootFolderIsEmpty,
        NeverRescanAfterRefresh,
        RescanAfterManualRefreshOnly
    }
}
