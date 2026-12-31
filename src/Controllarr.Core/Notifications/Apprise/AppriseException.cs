using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Apprise
{
    public class AppriseException : ControllarrException
    {
        public AppriseException(string message)
            : base(message)
        {
        }

        public AppriseException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
