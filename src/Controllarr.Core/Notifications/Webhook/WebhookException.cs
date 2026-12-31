using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Webhook
{
    public class WebhookException : ControllarrException
    {
        public WebhookException(string message)
            : base(message)
        {
        }

        public WebhookException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
