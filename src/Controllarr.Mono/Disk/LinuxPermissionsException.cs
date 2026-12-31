using Controllarr.Common.Exceptions;

namespace Controllarr.Mono.Disk
{
    public class LinuxPermissionsException : ControllarrException
    {
        public LinuxPermissionsException(string message, params object[] args)
            : base(message, args)
        {
        }

        public LinuxPermissionsException(string message)
            : base(message)
        {
        }
    }
}
