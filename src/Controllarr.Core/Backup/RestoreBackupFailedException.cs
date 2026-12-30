using System.Net;
using Controllarr.Core.Exceptions;

namespace Controllarr.Core.Backup
{
    public class RestoreBackupFailedException : NzbDroneClientException
    {
        public RestoreBackupFailedException(HttpStatusCode statusCode, string message, params object[] args)
            : base(statusCode, message, args)
        {
        }

        public RestoreBackupFailedException(HttpStatusCode statusCode, string message)
            : base(statusCode, message)
        {
        }
    }
}
