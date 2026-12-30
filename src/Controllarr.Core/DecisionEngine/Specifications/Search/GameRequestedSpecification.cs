using System;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications.Search
{
    public class GameRequestedSpecification : IDownloadDecisionEngineSpecification
    {
        private static readonly Regex ProtoBetaRegex = new Regex(@"\b(?:proto|prototype|beta)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ProtoBetaNumberRegex = new Regex(@"\b(?<kind>proto|prototype|beta)\s*#?\s*(?<num>\d+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex DemoRegex = new Regex(@"\b(?:demo|sample|preview|trial)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly Logger _logger;

        public GameRequestedSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteEpisode, ReleaseDecisionInformation information)
        {
            if (information.SearchCriteria == null)
            {
                return DownloadSpecDecision.Accept();
            }

            var requestedEpisodes = information.SearchCriteria.Episodes;
            var criteriaEpisodes = requestedEpisodes.Select(v => v.Id).ToHashSet();

            if (!remoteEpisode.Episodes.Any(e => criteriaEpisodes.Contains(e.Id)))
            {
                _logger.Debug("Release rejected since the game wasn't requested: {0}", remoteEpisode.ParsedEpisodeInfo);

                var firstMismatch = remoteEpisode.Episodes
                    .OrderBy(v => v.RegionNumber)
                    .ThenBy(v => v.GameNumber)
                    .FirstOrDefault();

                if (firstMismatch != null)
                {
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongGame, $"Game wasn't requested: {firstMismatch.Title}");
                }

                return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongGame, "Game wasn't requested");
            }

            if (requestedEpisodes.Any() && remoteEpisode.Release != null)
            {
                var releaseTitle = remoteEpisode.Release.Title ?? string.Empty;

                if (requestedEpisodes.All(e => ProtoBetaRegex.IsMatch($"{e.FinaleType} {e.Title}")))
                {
                    if (!ProtoBetaRegex.IsMatch(releaseTitle))
                    {
                        _logger.Debug("Release '{0}' rejected because requested game is a Proto/Beta variant.", releaseTitle);
                        return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongGame, "Release does not match requested pre-release variant (Proto/Beta)");
                    }

                    if (requestedEpisodes.Count == 1)
                    {
                        var requestedMatch = ProtoBetaNumberRegex.Match($"{requestedEpisodes[0].FinaleType} {requestedEpisodes[0].Title}");
                        var releaseMatch = ProtoBetaNumberRegex.Match(releaseTitle);
                        if (requestedMatch.Success && releaseMatch.Success &&
                            !string.Equals(requestedMatch.Groups["num"].Value, releaseMatch.Groups["num"].Value, StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.Debug("Release '{0}' rejected because numbered Proto/Beta variant does not match '{1}'.", releaseTitle, requestedMatch.Value);
                            return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongGame, $"Release does not match requested variant ({requestedMatch.Value})");
                        }
                    }
                }
                else if (requestedEpisodes.All(e => DemoRegex.IsMatch($"{e.FinaleType} {e.Title}")))
                {
                    if (!DemoRegex.IsMatch(releaseTitle))
                    {
                        _logger.Debug("Release '{0}' rejected because requested game is a Demo variant.", releaseTitle);
                        return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongGame, "Release does not match requested pre-release variant (Demo)");
                    }
                }
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
