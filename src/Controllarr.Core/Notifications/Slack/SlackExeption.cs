using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Slack
{
    public class SlackExeption : ControllarrException
    {
        public SlackExeption(string message)
            : base(message)
        {
        }

        public SlackExeption(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
