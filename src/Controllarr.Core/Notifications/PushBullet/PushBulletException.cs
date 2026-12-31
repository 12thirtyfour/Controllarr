using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Notifications.PushBullet
{
    public class PushBulletException : ControllarrException
    {
        public PushBulletException(string message)
            : base(message)
        {
        }

        public PushBulletException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
