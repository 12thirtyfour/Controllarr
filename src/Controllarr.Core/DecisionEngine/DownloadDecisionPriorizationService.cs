using System.Collections.Generic;
using System.Linq;

namespace Controllarr.Core.DecisionEngine
{
    public interface IPrioritizeDownloadDecision
    {
        List<DownloadDecision> PrioritizeDecisions(List<DownloadDecision> decisions);
    }

    public class DownloadDecisionPriorizationService : IPrioritizeDownloadDecision
    {
        public List<DownloadDecision> PrioritizeDecisions(List<DownloadDecision> decisions)
        {
            return decisions.Where(c => c.RemoteGame.Series != null)
                            .GroupBy(c => c.RemoteGame.Series.Id, (platformId, downloadDecisions) =>
                                {
                                    return downloadDecisions.OrderByDescending(decision => decision, new DownloadDecisionComparer());
                                })
                            .SelectMany(c => c)
                            .Union(decisions.Where(c => c.RemoteGame.Series == null))
                            .ToList();
        }
    }
}
