using Controllarr.Api.V5.Provider;
using NzbDrone.Core.Extras.Metadata;

namespace Controllarr.Api.V5.Metadata;

public class MetadataBulkResource : ProviderBulkResource<MetadataBulkResource>
{
}

public class MetadataBulkResourceMapper : ProviderBulkResourceMapper<MetadataBulkResource, MetadataDefinition>
{
}
