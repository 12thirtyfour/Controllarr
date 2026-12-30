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

            var romFileIds = episodes.Where(c => c.RomFileId != 0)
                                         .Select(c => c.RomFileId)
                                         .Distinct()
                                         .ToList();

            if (romFileIds.Count == 0)
            {
                return true;
            }

            var gameIds = episodes.Select(e => e.Id).ToHashSet();

            foreach (var romFileId in romFileIds)
            {
                var episodesInFile = _episodeService.GetEpisodesByFileId(romFileId);

                if (episodesInFile.Any(e => !gameIds.Contains(e.Id)))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
