using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Mailgun
{
    public class MailgunException : ControllarrException
    {
        public MailgunException(string message)
            : base(message)
        {
        }

        public MailgunException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
