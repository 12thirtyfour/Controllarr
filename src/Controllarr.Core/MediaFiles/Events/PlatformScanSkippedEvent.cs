using Controllarr.Common.Messaging;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Events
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
