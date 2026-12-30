using System.Net;
using Controllarr.Core.Exceptions;

namespace Controllarr.Core.Indexers;

public class ResolveIndexerException : NzbDroneClientException
{
    public ResolveIndexerException(string message, params object[] args)
        : base(HttpStatusCode.BadRequest, message, args)
    {
    }
}
