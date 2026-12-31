using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Indexers.Exceptions
{
    public class UnsupportedFeedException : ControllarrException
    {
        public UnsupportedFeedException(string message, params object[] args)
            : base(message, args)
        {
        }

        public UnsupportedFeedException(string message)
            : base(message)
        {
        }
    }
}
