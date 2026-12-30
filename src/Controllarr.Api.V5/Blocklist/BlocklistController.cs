using Controllarr.Core.Blocklisting;
using Controllarr.Core.Datastore;
using Controllarr.Core.Indexers;
using Controllarr.Http;
using Controllarr.Http.Extensions;
using Controllarr.Http.REST.Attributes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Blocklist;

[V5ApiController]
public class BlocklistController : Controller
{
    private readonly IBlocklistService _blocklistService;

    public BlocklistController(IBlocklistService blocklistService)
    {
        _blocklistService = blocklistService;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<PagingResource<BlocklistResource>> GetBlocklist([FromQuery] PagingRequestResource paging, [FromQuery] int[]? platformIds = null, [FromQuery] DownloadProtocol[]? protocols = null)
    {
        var pagingResource = new PagingResource<BlocklistResource>(paging);
        var pagingSpec = pagingResource.MapToPagingSpec<BlocklistResource, Controllarr.Core.Blocklisting.Blocklist>(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "date",
                "indexer",
                "quality",
                "platforms.sortTitle",
                "sourceTitle"
            },
            "date",
            SortDirection.Descending);

        if (platformIds?.Any() == true)
        {
            pagingSpec.FilterExpressions.Add(b => platformIds.Contains(b.PlatformId));
        }

        if (protocols?.Any() == true)
        {
            pagingSpec.FilterExpressions.Add(b => protocols.Contains(b.Protocol));
        }

        return TypedResults.Ok(pagingSpec.ApplyToPage(b => _blocklistService.Paged(pagingSpec), BlocklistResourceMapper.MapToResource));
    }

    [RestDeleteById]
    public NoContent DeleteBlocklist(int id)
    {
        _blocklistService.Delete(id);

        return TypedResults.NoContent();
    }

    [HttpDelete("bulk")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public NoContent Remove([FromBody] BlocklistBulkResource resource)
    {
        _blocklistService.Delete(resource.Ids);

        return TypedResults.NoContent();
    }
}
