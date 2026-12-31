using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Parser
{
    public class InvalidRegionException : ControllarrException
    {
        public InvalidRegionException(string message, params object[] args)
            : base(message, args)
        {
        }

        public InvalidRegionException(string message)
            : base(message)
        {
        }
    }
}
