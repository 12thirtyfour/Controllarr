using Controllarr.Core.Indexers;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public class ProtocolSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public ProtocolSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            _logger.Debug("Checking if release protocol is valid: {0}", subject.Release.DownloadProtocol);

            if (subject.Release.DownloadProtocol == DownloadProtocol.Unknown)
            {
                _logger.Debug("[{0}] Download protocol is unknown", subject.Release.Title);
                return DownloadSpecDecision.Reject(DownloadRejectionReason.ProtocolDisabled, "Download protocol is unknown");
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
