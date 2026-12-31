using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Exceptions
{
    public class SearchFailedException : ControllarrException
    {
        public SearchFailedException(string message)
            : base(message)
        {
        }
    }
}
