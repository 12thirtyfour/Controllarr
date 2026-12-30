using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public interface IDownloadDecisionEngineSpecification
    {
        RejectionType Type { get; }

        SpecificationPriority Priority { get; }

        DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information);
    }
}
