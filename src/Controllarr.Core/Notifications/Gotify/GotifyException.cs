using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.Gotify
{
    public class GotifyException : ControllarrException
    {
        public GotifyException(string message)
            : base(message)
        {
        }

        public GotifyException(string message, params object[] args)
            : base(message, args)
        {
        }

        public GotifyException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
