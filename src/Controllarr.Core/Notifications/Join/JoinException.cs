using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Join
{
    public class JoinException : ControllarrException
    {
        public JoinException(string message)
            : base(message)
        {
        }

        public JoinException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
