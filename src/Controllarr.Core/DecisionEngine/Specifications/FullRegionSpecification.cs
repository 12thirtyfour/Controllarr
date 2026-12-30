using System;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public class FullRegionSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public FullRegionSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            if (subject.ParsedEpisodeInfo.FullSeason)
            {
                _logger.Debug("Checking if all games in full region release have released. {0}", subject.Release.Title);

                if (subject.Episodes.Any(e => e.ReleaseDateUtc.HasValue && e.ReleaseDateUtc.Value.After(DateTime.UtcNow.AddHours(24))))
                {
                    _logger.Debug("Full region release {0} rejected. All games haven't released yet.", subject.Release.Title);
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.FullRegionNotReleased, "Full region release rejected. All games haven't released yet.");
                }
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
