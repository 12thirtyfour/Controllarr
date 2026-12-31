using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation
{
    public class AugmentingFailedException : ControllarrException
    {
        public AugmentingFailedException(string message, params object[] args)
            : base(message, args)
        {
        }

        public AugmentingFailedException(string message)
            : base(message)
        {
        }

        public AugmentingFailedException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }

        public AugmentingFailedException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
