using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Indexers.Exceptions
{
    public class ApiKeyException : ControllarrException
    {
        public ApiKeyException(string message, params object[] args)
            : base(message, args)
        {
        }

        public ApiKeyException(string message)
            : base(message)
        {
        }
    }
}
