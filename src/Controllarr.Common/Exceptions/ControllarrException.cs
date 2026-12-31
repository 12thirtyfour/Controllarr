using System;

namespace Controllarr.Common.Exceptions
{
    public abstract class ControllarrException : ApplicationException
    {
        protected ControllarrException(string message, params object[] args)
            : base(string.Format(message, args))
        {
        }

        protected ControllarrException(string message)
            : base(message)
        {
        }

        protected ControllarrException(string message, Exception innerException, params object[] args)
            : base(string.Format(message, args), innerException)
        {
        }

        protected ControllarrException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
