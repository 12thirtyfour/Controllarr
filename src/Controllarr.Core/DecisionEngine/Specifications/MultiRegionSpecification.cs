using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public class MultiRegionSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public MultiRegionSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Parsing;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            if (subject.ParsedEpisodeInfo.IsMultiSeason)
            {
                if (information.SearchCriteria is IndexerSearch.Definitions.RegionSearchCriteria { IsPlatformCollectionSearch: true })
                {
                    return DownloadSpecDecision.Accept();
                }

                _logger.Debug("Multi-region release {0} rejected. Not supported", subject.Release.Title);
                return DownloadSpecDecision.Reject(DownloadRejectionReason.MultiRegion, "Multi-region releases are not supported");
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
