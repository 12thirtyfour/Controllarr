using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Parser.Model;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Indexers
{
    [V3ApiController]
    public class IndexerFlagController : Controller
    {
        [HttpGet]
        public List<IndexerFlagResource> GetAll()
        {
            return Enum.GetValues(typeof(IndexerFlags)).Cast<IndexerFlags>().Select(f => new IndexerFlagResource
            {
                Id = (int)f,
                Name = f.ToString()
            }).ToList();
        }
    }
}
