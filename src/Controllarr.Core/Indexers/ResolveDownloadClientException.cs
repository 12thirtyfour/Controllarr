using System.Net;
using Controllarr.Core.Exceptions;

namespace Controllarr.Core.Indexers;

public class ResolveIndexerException : ControllarrClientException
{
    public ResolveIndexerException(string message, params object[] args)
        : base(HttpStatusCode.BadRequest, message, args)
    {
    }
}
