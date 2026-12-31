using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Configuration
{
    public class InvalidConfigFileException : ControllarrException
    {
        public InvalidConfigFileException(string message)
            : base(message)
        {
        }

        public InvalidConfigFileException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
