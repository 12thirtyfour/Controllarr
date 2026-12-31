using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Parser
{
    public class InvalidDateException : ControllarrException
    {
        public InvalidDateException(string message, params object[] args)
            : base(message, args)
        {
        }

        public InvalidDateException(string message)
            : base(message)
        {
        }
    }
}
