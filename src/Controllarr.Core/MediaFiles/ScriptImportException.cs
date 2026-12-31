using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.MediaFiles
{
    public class ScriptImportException : ControllarrException
    {
        public ScriptImportException(string message)
            : base(message)
        {
        }

        public ScriptImportException(string message, params object[] args)
            : base(message, args)
        {
        }

        public ScriptImportException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
