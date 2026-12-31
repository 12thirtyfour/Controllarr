using Controllarr.Common.Exceptions;

namespace Controllarr.Common.Disk
{
    public class NotParentException : ControllarrException
    {
        public NotParentException(string message, params object[] args)
            : base(message, args)
        {
        }

        public NotParentException(string message)
            : base(message)
        {
        }
    }
}
