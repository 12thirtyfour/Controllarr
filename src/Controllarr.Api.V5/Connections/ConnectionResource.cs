using Controllarr.Api.V5.Provider;
using Controllarr.Core.Notifications;

namespace Controllarr.Api.V5.Connections;

public class ConnectionResource : ProviderResource<ConnectionResource>
{
    public string? Link { get; set; }
    public bool OnGrab { get; set; }
    public bool OnDownload { get; set; }
    public bool OnUpgrade { get; set; }
    public bool OnImportComplete { get; set; }
    public bool OnRename { get; set; }
    public bool OnSeriesAdd { get; set; }
    public bool OnSeriesDelete { get; set; }
    public bool OnRomFileDelete { get; set; }
    public bool OnRomFileDeleteForUpgrade { get; set; }
    public bool OnHealthIssue { get; set; }
    public bool IncludeHealthWarnings { get; set; }
    public bool OnHealthRestored { get; set; }
    public bool OnApplicationUpdate { get; set; }
    public bool OnManualInteractionRequired { get; set; }
    public bool OnHashVerificationFailure { get; set; }
    public bool OnDatCatalogUpdate { get; set; }
    public bool OnDiscCompressionComplete { get; set; }
    public bool SupportsOnGrab { get; set; }
    public bool SupportsOnDownload { get; set; }
    public bool SupportsOnUpgrade { get; set; }
    public bool SupportsOnImportComplete { get; set; }
    public bool SupportsOnRename { get; set; }
    public bool SupportsOnSeriesAdd { get; set; }
    public bool SupportsOnSeriesDelete { get; set; }
    public bool SupportsOnRomFileDelete { get; set; }
    public bool SupportsOnRomFileDeleteForUpgrade { get; set; }
    public bool SupportsOnHealthIssue { get; set; }
    public bool SupportsOnHealthRestored { get; set; }
    public bool SupportsOnApplicationUpdate { get; set; }
    public bool SupportsOnManualInteractionRequired { get; set; }
    public bool SupportsOnHashVerificationFailure { get; set; }
    public bool SupportsOnDatCatalogUpdate { get; set; }
    public bool SupportsOnDiscCompressionComplete { get; set; }
    public string? TestCommand { get; set; }
}

public class ConnectionResourceMapper : ProviderResourceMapper<ConnectionResource, NotificationDefinition>
{
    public override ConnectionResource ToResource(NotificationDefinition definition)
    {
        var resource = base.ToResource(definition);

        resource.OnGrab = definition.OnGrab;
        resource.OnDownload = definition.OnDownload;
        resource.OnUpgrade = definition.OnUpgrade;
        resource.OnImportComplete = definition.OnImportComplete;
        resource.OnRename = definition.OnRename;
        resource.OnSeriesAdd = definition.OnSeriesAdd;
        resource.OnSeriesDelete = definition.OnSeriesDelete;
        resource.OnRomFileDelete = definition.OnEpisodeFileDelete;
        resource.OnRomFileDeleteForUpgrade = definition.OnEpisodeFileDeleteForUpgrade;
        resource.OnHealthIssue = definition.OnHealthIssue;
        resource.IncludeHealthWarnings = definition.IncludeHealthWarnings;
        resource.OnHealthRestored = definition.OnHealthRestored;
        resource.OnApplicationUpdate = definition.OnApplicationUpdate;
        resource.OnManualInteractionRequired = definition.OnManualInteractionRequired;
        resource.OnHashVerificationFailure = definition.OnHashVerificationFailure;
        resource.OnDatCatalogUpdate = definition.OnDatCatalogUpdate;
        resource.OnDiscCompressionComplete = definition.OnDiscCompressionComplete;
        resource.SupportsOnGrab = definition.SupportsOnGrab;
        resource.SupportsOnDownload = definition.SupportsOnDownload;
        resource.SupportsOnUpgrade = definition.SupportsOnUpgrade;
        resource.SupportsOnImportComplete = definition.SupportsOnImportComplete;
        resource.SupportsOnRename = definition.SupportsOnRename;
        resource.SupportsOnSeriesAdd = definition.SupportsOnPlatformAdd;
        resource.SupportsOnSeriesDelete = definition.SupportsOnPlatformDelete;
        resource.SupportsOnRomFileDelete = definition.SupportsOnRomFileDelete;
        resource.SupportsOnRomFileDeleteForUpgrade = definition.SupportsOnRomFileDeleteForUpgrade;
        resource.SupportsOnHealthIssue = definition.SupportsOnHealthIssue;
        resource.SupportsOnHealthRestored = definition.SupportsOnHealthRestored;
        resource.SupportsOnApplicationUpdate = definition.SupportsOnApplicationUpdate;
        resource.SupportsOnManualInteractionRequired = definition.SupportsOnManualInteractionRequired;
        resource.SupportsOnHashVerificationFailure = definition.SupportsOnHashVerificationFailure;
        resource.SupportsOnDatCatalogUpdate = definition.SupportsOnDatCatalogUpdate;
        resource.SupportsOnDiscCompressionComplete = definition.SupportsOnDiscCompressionComplete;

        return resource;
    }

    public override NotificationDefinition ToModel(ConnectionResource resource, NotificationDefinition? existingDefinition)
    {
        var definition = base.ToModel(resource, existingDefinition);

        definition.OnGrab = resource.OnGrab;
        definition.OnDownload = resource.OnDownload;
        definition.OnUpgrade = resource.OnUpgrade;
        definition.OnImportComplete = resource.OnImportComplete;
        definition.OnRename = resource.OnRename;
        definition.OnSeriesAdd = resource.OnSeriesAdd;
        definition.OnSeriesDelete = resource.OnSeriesDelete;
        definition.OnEpisodeFileDelete = resource.OnRomFileDelete;
        definition.OnEpisodeFileDeleteForUpgrade = resource.OnRomFileDeleteForUpgrade;
        definition.OnHealthIssue = resource.OnHealthIssue;
        definition.IncludeHealthWarnings = resource.IncludeHealthWarnings;
        definition.OnHealthRestored = resource.OnHealthRestored;
        definition.OnApplicationUpdate = resource.OnApplicationUpdate;
        definition.OnManualInteractionRequired = resource.OnManualInteractionRequired;
        definition.OnHashVerificationFailure = resource.OnHashVerificationFailure;
        definition.OnDatCatalogUpdate = resource.OnDatCatalogUpdate;
        definition.OnDiscCompressionComplete = resource.OnDiscCompressionComplete;
        definition.SupportsOnGrab = resource.SupportsOnGrab;
        definition.SupportsOnDownload = resource.SupportsOnDownload;
        definition.SupportsOnUpgrade = resource.SupportsOnUpgrade;
        definition.SupportsOnImportComplete = resource.SupportsOnImportComplete;
        definition.SupportsOnRename = resource.SupportsOnRename;
        definition.SupportsOnPlatformAdd = resource.SupportsOnSeriesAdd;
        definition.SupportsOnPlatformDelete = resource.SupportsOnSeriesDelete;
        definition.SupportsOnRomFileDelete = resource.SupportsOnRomFileDelete;
        definition.SupportsOnRomFileDeleteForUpgrade = resource.SupportsOnRomFileDeleteForUpgrade;
        definition.SupportsOnHealthIssue = resource.SupportsOnHealthIssue;
        definition.SupportsOnHealthRestored = resource.SupportsOnHealthRestored;
        definition.SupportsOnApplicationUpdate = resource.SupportsOnApplicationUpdate;
        definition.SupportsOnManualInteractionRequired = resource.SupportsOnManualInteractionRequired;
        definition.SupportsOnHashVerificationFailure = resource.SupportsOnHashVerificationFailure;
        definition.SupportsOnDatCatalogUpdate = resource.SupportsOnDatCatalogUpdate;
        definition.SupportsOnDiscCompressionComplete = resource.SupportsOnDiscCompressionComplete;

        return definition;
    }
}
