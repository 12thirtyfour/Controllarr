using System.Collections.Generic;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.Indexers
{
    public interface IParseIndexerResponse
    {
        IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse);
    }
}
