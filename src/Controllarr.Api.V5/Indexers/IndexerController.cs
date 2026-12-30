using Controllarr.Api.V5.Provider;
using Controllarr.Core.Indexers;
using Controllarr.Core.Validation;
using Controllarr.Http;
using Controllarr.SignalR;
using FluentValidation;

namespace Controllarr.Api.V5.Indexers;

[V5ApiController]
public class IndexerController : ProviderControllerBase<IndexerResource, IndexerBulkResource, IIndexer, IndexerDefinition>
{
    public static readonly IndexerResourceMapper ResourceMapper = new();
    public static readonly IndexerBulkResourceMapper BulkResourceMapper = new();

    public IndexerController(IBroadcastSignalRMessage signalRBroadcaster,
        IndexerFactory indexerFactory,
        DownloadClientExistsValidator downloadClientExistsValidator)
        : base(signalRBroadcaster, indexerFactory, "indexer", ResourceMapper, BulkResourceMapper)
    {
        SharedValidator.RuleFor(c => c.Priority).InclusiveBetween(1, 50);
        SharedValidator.RuleFor(c => c.SeasonSearchMaximumSingleGameAge).GreaterThanOrEqualTo(0);
        SharedValidator.RuleFor(c => c.DownloadClientId).SetValidator(downloadClientExistsValidator);
    }
}
