using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public class AcceptableSizeSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly IGameService _episodeService;
        private readonly Logger _logger;

        public AcceptableSizeSpecification(IGameService episodeService, Logger logger)
        {
            _episodeService = episodeService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            // Video runtime-based size filtering is obsolete in Controllarr. Media size caps are enforced by MaximumSizeSpecification.
            return DownloadSpecDecision.Accept();
        }
    }
}
