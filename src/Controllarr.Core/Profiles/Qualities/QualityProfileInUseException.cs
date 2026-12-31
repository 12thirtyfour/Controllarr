using System.Net;
using Controllarr.Core.Exceptions;

namespace Controllarr.Core.Profiles.Qualities
{
    public class QualityProfileInUseException : ControllarrClientException
    {
        public QualityProfileInUseException(string name)
            : base(HttpStatusCode.BadRequest, "QualityProfile [{0}] is in use.", name)
        {
        }
    }
}
