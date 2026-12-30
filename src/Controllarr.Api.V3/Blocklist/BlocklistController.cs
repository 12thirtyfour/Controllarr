using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Blocklisting;
using Controllarr.Core.Datastore;
using Controllarr.Core.Indexers;
using Controllarr.Http;
using Controllarr.Http.Extensions;
using Controllarr.Http.REST.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Blocklist
{
    [V3ApiController]
    public class BlocklistController : Controller
    {
        private readonly IBlocklistService _blocklistService;

        public BlocklistController(IBlocklistService blocklistService)
        {
            _blocklistService = blocklistService;
        }

        [HttpGet]
        [Produces("application/json")]
        public PagingResource<BlocklistResource> GetBlocklist([FromQuery] PagingRequestResource paging, [FromQuery] int[] platformIds = null, [FromQuery] DownloadProtocol[] protocols = null)
        {
            var pagingResource = new PagingResource<BlocklistResource>(paging);
            var pagingSpec = pagingResource.MapToPagingSpec<BlocklistResource, Controllarr.Core.Blocklisting.Blocklist>(
                new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "date",
                    "indexer",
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

            return pagingSpec.ApplyToPage(b => _blocklistService.Paged(pagingSpec), BlocklistResourceMapper.MapToResource);
        }

        [RestDeleteById]
        public void DeleteBlocklist(int id)
        {
            _blocklistService.Delete(id);
        }

        [HttpDelete("bulk")]
        [Produces("application/json")]
        public object Remove([FromBody] BlocklistBulkResource resource)
        {
            _blocklistService.Delete(resource.Ids);

            return new { };
        }
    }
}
