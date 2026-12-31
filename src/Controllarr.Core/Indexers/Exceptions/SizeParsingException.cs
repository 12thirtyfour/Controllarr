using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Indexers.Exceptions
{
    public class SizeParsingException : ControllarrException
    {
        public SizeParsingException(string message, params object[] args)
            : base(message, args)
        {
        }
    }
}
