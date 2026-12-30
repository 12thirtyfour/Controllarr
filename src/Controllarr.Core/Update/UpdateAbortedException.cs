using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Update
{
    public class UpdateFailedException : NzbDroneException
    {
        public UpdateFailedException(string message, params object[] args)
            : base(message, args)
        {
        }

        public UpdateFailedException(string message)
            : base(message)
        {
        }
    }
}
