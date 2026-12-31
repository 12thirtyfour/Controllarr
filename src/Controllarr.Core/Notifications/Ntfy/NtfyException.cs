using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Ntfy
{
    public class NtfyException : ControllarrException
    {
        public NtfyException(string message)
            : base(message)
        {
        }

        public NtfyException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
