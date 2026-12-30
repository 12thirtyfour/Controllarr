using System.Collections.Generic;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.ThingiProvider;

namespace Controllarr.Core.Notifications
{
    public interface INotification : IProvider
    {
        string Link { get; }

        void OnGrab(GrabMessage grabMessage);
        void OnDownload(DownloadMessage message);
        void OnRename(Platform series, List<RenamedRomFile> renamedFiles);
        void OnImportComplete(ImportCompleteMessage message);
        void OnEpisodeFileDelete(GameDeleteMessage deleteMessage);
        void OnSeriesAdd(PlatformAddMessage message);
        void OnSeriesDelete(PlatformDeleteMessage deleteMessage);
        void OnHealthIssue(HealthCheck.HealthCheck healthCheck);
        void OnHealthRestored(HealthCheck.HealthCheck previousCheck);
        void OnApplicationUpdate(ApplicationUpdateMessage updateMessage);
        void OnManualInteractionRequired(ManualInteractionRequiredMessage message);
        void OnHashVerificationFailure(HashVerificationFailureMessage message);
        void OnDatCatalogUpdate(DatCatalogUpdateMessage message);
        void OnDiscCompressionComplete(DiscCompressionCompleteMessage message);
        void ProcessQueue();
        bool SupportsOnGrab { get; }
        bool SupportsOnDownload { get; }
        bool SupportsOnUpgrade { get; }
        bool SupportsOnImportComplete { get; }
        bool SupportsOnRename { get; }
        bool SupportsOnPlatformAdd { get; }
        bool SupportsOnPlatformDelete { get; }
        bool SupportsOnRomFileDelete { get; }
        bool SupportsOnRomFileDeleteForUpgrade { get; }
        bool SupportsOnHealthIssue { get; }
        bool SupportsOnHealthRestored { get; }
        bool SupportsOnApplicationUpdate { get; }
        bool SupportsOnManualInteractionRequired { get; }
        bool SupportsOnHashVerificationFailure { get; }
        bool SupportsOnDatCatalogUpdate { get; }
        bool SupportsOnDiscCompressionComplete { get; }
    }
}
