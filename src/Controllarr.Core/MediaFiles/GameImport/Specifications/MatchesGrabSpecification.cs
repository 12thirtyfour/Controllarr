using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class MatchesGrabSpecification : IImportDecisionEngineSpecification
    {
        private readonly IGameService _episodeService;
        private readonly Logger _logger;

        public MatchesGrabSpecification(IGameService episodeService, Logger logger)
        {
            _episodeService = episodeService;
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (localEpisode.ExistingFile)
            {
                return ImportSpecDecision.Accept();
            }

            var releaseInfo = localEpisode.Release;

            if (releaseInfo == null || releaseInfo.EpisodeIds.Empty())
            {
                return ImportSpecDecision.Accept();
            }

            if (releaseInfo.ReleaseType == ReleaseType.SeasonPack)
            {
                return ImportSpecDecision.Accept();
            }

            var unexpected = localEpisode.Episodes.Where(e => releaseInfo.EpisodeIds.All(o => o != e.Id)).ToList();

            if (unexpected.Any() && _episodeService != null && releaseInfo.EpisodeIds.Any())
            {
                var grabbedEpisodes = _episodeService.GetEpisodes(releaseInfo.EpisodeIds) ?? new List<Game>();
                var grabbedTitles = grabbedEpisodes
                    .Select(g => g.Title?.CleanSeriesTitle())
                    .Where(t => t.IsNotNullOrWhiteSpace())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var cleanReleaseTitle = releaseInfo.Title?.CleanSeriesTitle();

                unexpected = unexpected.Where(e =>
                {
                    if (e.Monitored && e.PlatformId != 0 && grabbedEpisodes.Any(g => g.PlatformId == e.PlatformId))
                    {
                        var cleanTitle = e.Title?.CleanSeriesTitle();
                        if (cleanTitle != null)
                        {
                            if (grabbedTitles.Contains(cleanTitle))
                            {
                                return false;
                            }

                            if (cleanReleaseTitle != null && cleanReleaseTitle.Contains(cleanTitle, StringComparison.OrdinalIgnoreCase))
                            {
                                return false;
                            }
                        }
                    }

                    return true;
                }).ToList();
            }

            if (unexpected.Any())
            {
                if (localEpisode.RomHashVerified && unexpected.All(e => e.Monitored))
                {
                    _logger.Debug("Accepting verified ROM(s) for monitored game(s) not in grabbed release: {0}", FormatGame(unexpected));
                    return ImportSpecDecision.Accept();
                }

                _logger.Debug("Unexpected game(s) in file: {0}", FormatGame(unexpected));

                if (unexpected.Count == 1)
                {
                    return ImportSpecDecision.Reject(ImportRejectionReason.GameNotFoundInRelease, "Game '{0}' was not found in the grabbed release: {1}", FormatGame(unexpected), releaseInfo.Title);
                }

                return ImportSpecDecision.Reject(ImportRejectionReason.GameNotFoundInRelease, "Games '{0}' were not found in the grabbed release: {1}", FormatGame(unexpected), releaseInfo.Title);
            }

            return ImportSpecDecision.Accept();
        }

        private string FormatGame(List<Game> episodes)
        {
            return string.Join(", ", episodes.Select(e => string.IsNullOrWhiteSpace(e.Title) ? $"#{e.Id}" : e.Title));
        }
    }
}
