using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Organizer
{
    public class NamingFormatException : ControllarrException
    {
        public NamingFormatException(string message, params object[] args)
            : base(message, args)
        {
        }

        public NamingFormatException(string message)
            : base(message)
        {
        }
    }
}
