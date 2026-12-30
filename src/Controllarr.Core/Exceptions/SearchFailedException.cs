using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Exceptions
{
    public class SearchFailedException : NzbDroneException
    {
        public SearchFailedException(string message)
            : base(message)
        {
        }
    }
}
