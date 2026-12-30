using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public class SplitGameSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public SplitGameSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            if (subject.ParsedEpisodeInfo.IsSplitEpisode)
            {
                _logger.Debug("Split game release {0} rejected. Not supported", subject.Release.Title);
                return DownloadSpecDecision.Reject(DownloadRejectionReason.SplitGame, "Split game releases are not supported");
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
