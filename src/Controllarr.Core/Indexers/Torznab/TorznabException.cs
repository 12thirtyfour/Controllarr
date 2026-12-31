using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Indexers.Torznab
{
    public class TorznabException : ControllarrException
    {
        public TorznabException(string message, params object[] args)
            : base(message, args)
        {
        }

        public TorznabException(string message)
            : base(message)
        {
        }
    }
}
