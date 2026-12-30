using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public class SameGamesSpecification
    {
        private readonly IGameService _episodeService;

        public SameGamesSpecification(IGameService episodeService)
        {
            _episodeService = episodeService;
        }

        public bool IsSatisfiedBy(List<Game> episodes)
        {
            if (episodes == null || episodes.Count == 0)
            {
                return true;
            }

            var episodeFileIds = episodes.Where(c => c.RomFileId != 0)
                                         .Select(c => c.RomFileId)
                                         .Distinct()
                                         .ToList();

            if (episodeFileIds.Count == 0)
            {
                return true;
            }

            var episodeIds = episodes.Select(e => e.Id).ToHashSet();

            foreach (var episodeFileId in episodeFileIds)
            {
                var episodesInFile = _episodeService.GetEpisodesByFileId(episodeFileId);

                if (episodesInFile.Any(e => !episodeIds.Contains(e.Id)))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
