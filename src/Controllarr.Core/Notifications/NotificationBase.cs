using System;
using System.Collections.Generic;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.ThingiProvider;
using FluentValidation.Results;

namespace Controllarr.Core.Notifications
{
    public abstract class NotificationBase<TSettings> : INotification
        where TSettings : NotificationSettingsBase<TSettings>, new()
    {
        protected const string GAME_GRABBED_TITLE = "Game Grabbed";
        protected const string GAME_DOWNLOADED_TITLE = "Game Downloaded";
        protected const string IMPORT_COMPLETE_TITLE = "Import Complete";
        protected const string GAME_DELETED_TITLE = "Game Deleted";
        protected const string PLATFORM_ADDED_TITLE = "Platform Added";
        protected const string PLATFORM_DELETED_TITLE = "Platform Deleted";
        protected const string HEALTH_ISSUE_TITLE = "Health Check Failure";
        protected const string HEALTH_RESTORED_TITLE = "Health Check Restored";
        protected const string APPLICATION_UPDATE_TITLE = "Application Updated";
        protected const string MANUAL_INTERACTION_REQUIRED_TITLE = "Manual Interaction";
        protected const string HASH_VERIFICATION_FAILURE_TITLE = "Hash Verification Failure";
        protected const string DAT_CATALOG_UPDATE_TITLE = "DAT Catalog Updated";
        protected const string DISC_COMPRESSION_COMPLETE_TITLE = "Disc Compression Complete";

        protected const string GAME_GRABBED_TITLE_BRANDED = "Controllarr - " + GAME_GRABBED_TITLE;
        protected const string GAME_DOWNLOADED_TITLE_BRANDED = "Controllarr - " + GAME_DOWNLOADED_TITLE;
        protected const string IMPORT_COMPLETE_TITLE_BRANDED = "Controllarr - " + IMPORT_COMPLETE_TITLE;
        protected const string GAME_DELETED_TITLE_BRANDED = "Controllarr - " + GAME_DELETED_TITLE;
        protected const string PLATFORM_ADDED_TITLE_BRANDED = "Controllarr - " + PLATFORM_ADDED_TITLE;
        protected const string PLATFORM_DELETED_TITLE_BRANDED = "Controllarr - " + PLATFORM_DELETED_TITLE;
        protected const string HEALTH_ISSUE_TITLE_BRANDED = "Controllarr - " + HEALTH_ISSUE_TITLE;
        protected const string HEALTH_RESTORED_TITLE_BRANDED = "Controllarr - " + HEALTH_RESTORED_TITLE;
        protected const string APPLICATION_UPDATE_TITLE_BRANDED = "Controllarr - " + APPLICATION_UPDATE_TITLE;
        protected const string MANUAL_INTERACTION_REQUIRED_TITLE_BRANDED = "Controllarr - " + MANUAL_INTERACTION_REQUIRED_TITLE;
        protected const string HASH_VERIFICATION_FAILURE_TITLE_BRANDED = "Controllarr - " + HASH_VERIFICATION_FAILURE_TITLE;
        protected const string DAT_CATALOG_UPDATE_TITLE_BRANDED = "Controllarr - " + DAT_CATALOG_UPDATE_TITLE;
        protected const string DISC_COMPRESSION_COMPLETE_TITLE_BRANDED = "Controllarr - " + DISC_COMPRESSION_COMPLETE_TITLE;

        public abstract string Name { get; }

        public Type ConfigContract => typeof(TSettings);

        public virtual ProviderMessage Message => null;

        public IEnumerable<ProviderDefinition> DefaultDefinitions => new List<ProviderDefinition>();

        public ProviderDefinition Definition { get; set; }
        public abstract ValidationResult Test();

        public abstract string Link { get; }

        public virtual void OnGrab(GrabMessage grabMessage)
        {
        }

        public virtual void OnDownload(DownloadMessage message)
        {
        }

        public virtual void OnImportComplete(ImportCompleteMessage message)
        {
        }

        public virtual void OnRename(Platform series, List<RenamedRomFile> renamedFiles)
        {
        }

        public virtual void OnEpisodeFileDelete(GameDeleteMessage deleteMessage)
        {
        }

        public virtual void OnSeriesAdd(PlatformAddMessage message)
        {
        }

        public virtual void OnSeriesDelete(PlatformDeleteMessage deleteMessage)
        {
        }

        public virtual void OnHealthIssue(HealthCheck.HealthCheck healthCheck)
        {
        }

        public virtual void OnHealthRestored(HealthCheck.HealthCheck previousCheck)
        {
        }

        public virtual void OnApplicationUpdate(ApplicationUpdateMessage updateMessage)
        {
        }

        public virtual void OnManualInteractionRequired(ManualInteractionRequiredMessage message)
        {
        }

        public virtual void OnHashVerificationFailure(HashVerificationFailureMessage message)
        {
        }

        public virtual void OnDatCatalogUpdate(DatCatalogUpdateMessage message)
        {
        }

        public virtual void OnDiscCompressionComplete(DiscCompressionCompleteMessage message)
        {
        }

        public virtual void ProcessQueue()
        {
        }

        public bool SupportsOnGrab => HasConcreteImplementation("OnGrab");
        public bool SupportsOnRename => HasConcreteImplementation("OnRename");
        public bool SupportsOnDownload => HasConcreteImplementation("OnDownload");
        public bool SupportsOnUpgrade => SupportsOnDownload;
        public bool SupportsOnImportComplete => HasConcreteImplementation("OnImportComplete");
        public bool SupportsOnPlatformAdd => HasConcreteImplementation("OnSeriesAdd");
        public bool SupportsOnPlatformDelete => HasConcreteImplementation("OnSeriesDelete");
        public bool SupportsOnRomFileDelete => HasConcreteImplementation("OnEpisodeFileDelete");
        public bool SupportsOnRomFileDeleteForUpgrade => SupportsOnRomFileDelete;
        public bool SupportsOnHealthIssue => HasConcreteImplementation("OnHealthIssue");
        public bool SupportsOnHealthRestored => HasConcreteImplementation("OnHealthRestored");
        public bool SupportsOnApplicationUpdate => HasConcreteImplementation("OnApplicationUpdate");
        public bool SupportsOnManualInteractionRequired => HasConcreteImplementation("OnManualInteractionRequired");
        public bool SupportsOnHashVerificationFailure => HasConcreteImplementation("OnHashVerificationFailure");
        public bool SupportsOnDatCatalogUpdate => HasConcreteImplementation("OnDatCatalogUpdate");
        public bool SupportsOnDiscCompressionComplete => HasConcreteImplementation("OnDiscCompressionComplete");

        protected TSettings Settings => (TSettings)Definition.Settings;

        public override string ToString()
        {
            return GetType().Name;
        }

        public virtual object RequestAction(string action, IDictionary<string, string> query)
        {
            return null;
        }

        private bool HasConcreteImplementation(string methodName)
        {
            var method = GetType().GetMethod(methodName);

            if (method == null)
            {
                throw new MissingMethodException(GetType().Name, Name);
            }

            return !method.DeclaringType.IsAbstract;
        }
    }
}
