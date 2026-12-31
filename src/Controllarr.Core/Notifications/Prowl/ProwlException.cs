using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Prowl
{
    public class ProwlException : ControllarrException
    {
        public ProwlException(string message)
            : base(message)
        {
        }

        public ProwlException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
