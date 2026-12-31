using System.Net;
using Controllarr.Core.Exceptions;

namespace Controllarr.Core.Download;

public class ResolveDownloadClientException : ControllarrClientException
{
    public ResolveDownloadClientException(string message, params object[] args)
        : base(HttpStatusCode.BadRequest, message, args)
    {
    }
}
