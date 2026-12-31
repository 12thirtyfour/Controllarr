using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Discord
{
    public class DiscordException : ControllarrException
    {
        public DiscordException(string message)
            : base(message)
        {
        }

        public DiscordException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
