using System;
using System.Net;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Exceptions
{
    public class ControllarrClientException : ControllarrException
    {
        public HttpStatusCode StatusCode { get; private set; }

        public ControllarrClientException(HttpStatusCode statusCode, string message, params object[] args)
            : base(message, args)
        {
            StatusCode = statusCode;
        }

        public ControllarrClientException(HttpStatusCode statusCode, string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
            StatusCode = statusCode;
        }

        public ControllarrClientException(HttpStatusCode statusCode, string message)
            : base(message)
        {
            StatusCode = statusCode;
        }
    }
}
