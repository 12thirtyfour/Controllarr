using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.SendGrid
{
    public class SendGridException : ControllarrException
    {
        public SendGridException(string message)
            : base(message)
        {
        }

        public SendGridException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
