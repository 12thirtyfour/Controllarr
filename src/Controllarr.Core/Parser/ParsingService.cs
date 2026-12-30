using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.Parser
{
    public interface IParsingService
    {
        Platform GetSeries(string title);
        RemoteGame Map(ParsedGameInfo parsedGameInfo, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null);
        RemoteGame Map(ParsedGameInfo parsedGameInfo, Platform series);
        RemoteGame Map(ParsedGameInfo parsedGameInfo, int seriesId, IEnumerable<int> episodeIds);
        List<Game> GetEpisodes(ParsedGameInfo parsedGameInfo, Platform series, bool sceneSource, SearchCriteriaBase searchCriteria = null);
        ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedGameInfo, string releaseTitle, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null);
        ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedGameInfo, string releaseTitle, Platform series);
    }

    public class ParsingService : IParsingService
    {
        private readonly IGameService _episodeService;
        private readonly IPlatformService _seriesService;
        private readonly Logger _logger;

        public ParsingService(IGameService episodeService,
                              IPlatformService seriesService,
                              Logger logger)
        {
            _episodeService = episodeService;
            _seriesService = seriesService;
            _logger = logger;
        }

        public Platform GetSeries(string title)
        {
            var parsedGameInfo = Parser.ParseTitle(title);

            if (parsedGameInfo == null)
            {
                return _seriesService.FindByTitle(title);
            }

            var series = _seriesService.FindByTitle(parsedGameInfo.SeriesTitle);

            if (series == null && parsedGameInfo.SeriesTitleInfo.AllTitles != null)
            {
                series = GetSeriesByAllTitles(parsedGameInfo);
            }

            if (series == null)
            {
                series = _seriesService.FindByTitle(parsedGameInfo.SeriesTitleInfo.TitleWithoutYear,
                                                    parsedGameInfo.SeriesTitleInfo.Year);
            }

            return series;
        }

        private Platform GetSeriesByAllTitles(ParsedGameInfo parsedGameInfo)
        {
            var year = parsedGameInfo.SeriesTitleInfo.Year;
            Platform foundSeries = null;
            int? foundCatalogId = null;

            // Match each title individually, they must all resolve to the same catalog ID
            foreach (var title in parsedGameInfo.SeriesTitleInfo.AllTitles)
            {
                Platform series = null;

                if (year > 0)
                {
                    series = _seriesService.FindByTitle(title, year);

                    // Fall back to title + year being part of the title, this will allow
                    // matching platforms with the same name that include the year in the title.
                    if (series == null)
                    {
                        series = _seriesService.FindByTitle($"{title} {year}");
                    }
                }
                else
                {
                    series = _seriesService.FindByTitle(title);
                }

                var catalogId = series?.CatalogId;

                if (!catalogId.HasValue)
                {
                    _logger.Trace("Title {0} not matching any platform.", title);
                    continue;
                }

                if (foundCatalogId.HasValue && catalogId != foundCatalogId)
                {
                    _logger.Trace("Title {0} both matches catalog ID {1} and {2}, no platform selected.", parsedGameInfo.SeriesTitle, foundCatalogId, catalogId);
                    return null;
                }

                if (foundSeries == null)
                {
                    foundSeries = series;
                }

                foundCatalogId = catalogId;
            }

            if (foundSeries == null && foundCatalogId.HasValue)
            {
                foundSeries = _seriesService.FindByCatalogId(foundCatalogId.Value);
            }

            return foundSeries;
        }

        private Platform GetSeriesAliasTitleAndYear(ParsedGameInfo parsedGameInfo)
        {
            return null;
        }

        public RemoteGame Map(ParsedGameInfo parsedGameInfo, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null)
        {
            return Map(parsedGameInfo, catalogId, externalId, legacyId, null, searchCriteria);
        }

        public RemoteGame Map(ParsedGameInfo parsedGameInfo, Platform series)
        {
            return Map(parsedGameInfo, 0, 0, null, series, null);
        }

        public RemoteGame Map(ParsedGameInfo parsedGameInfo, int seriesId, IEnumerable<int> episodeIds)
        {
            return new RemoteGame
                   {
                       ParsedGameInfo = parsedGameInfo,
                       Series = _seriesService.GetSeries(seriesId),
                       Episodes = _episodeService.GetEpisodes(episodeIds)
                   };
        }

        private RemoteGame Map(ParsedGameInfo parsedGameInfo, int catalogId, int externalId, string legacyId, Platform series, SearchCriteriaBase searchCriteria)
        {
            var remoteGame = new RemoteGame
            {
                ParsedGameInfo = parsedGameInfo,
                MappedSeasonNumber = parsedGameInfo.SeasonNumber
            };

            var sceneSource = true;

            if (series == null)
            {
                var seriesMatch = FindSeries(parsedGameInfo, catalogId, searchCriteria);

                if (seriesMatch != null)
                {
                    series = seriesMatch.Series;
                    remoteGame.PlatformMatchType = seriesMatch.MatchType;
                }
            }

            if (series != null)
            {
                remoteGame.Series = series;

                // Non-official order doesn't support remapped season numbers, clearing it out
                if (series.SeasonType != SeasonType.Official)
                {
                    if (parsedGameInfo.SeasonNumber.HasValue)
                    {
                        remoteGame.MappedSeasonNumber = parsedGameInfo.SeasonNumber;
                    }

                    sceneSource = false;
                }

                if (remoteGame.MappedSeasonNumber.HasValue &&
                    ValidateParsedGameInfo.ValidateForPlatformType(parsedGameInfo, series))
                {
                    remoteGame.Episodes = GetEpisodes(parsedGameInfo, series, remoteGame.MappedSeasonNumber.Value, sceneSource, searchCriteria);
                }
            }

            remoteGame.Languages = parsedGameInfo.Languages;

            if (remoteGame.Episodes == null)
            {
                remoteGame.Episodes = new List<Game>();
            }

            if (searchCriteria != null)
            {
                var requestedEpisodes = searchCriteria.Episodes.ToDictionaryIgnoreDuplicates(v => v.Id);
                remoteGame.EpisodeRequested = remoteGame.Episodes.Any(v => requestedEpisodes.ContainsKey(v.Id));
            }

            return remoteGame;
        }

        public List<Game> GetEpisodes(ParsedGameInfo parsedGameInfo, Platform series, bool sceneSource, SearchCriteriaBase searchCriteria = null)
        {
            if (sceneSource)
            {
                var remoteGame = Map(parsedGameInfo, 0, 0, null, series, searchCriteria);

                return remoteGame.Episodes;
            }

            if (!parsedGameInfo.SeasonNumber.HasValue)
            {
                return new List<Game>();
            }

            return GetEpisodes(parsedGameInfo, series, parsedGameInfo.SeasonNumber.Value, sceneSource, searchCriteria);
        }

        private List<Game> GetEpisodes(ParsedGameInfo parsedGameInfo, Platform series, int mappedSeasonNumber, bool sceneSource, SearchCriteriaBase searchCriteria)
        {
            if (parsedGameInfo.FullSeason)
            {
                if (parsedGameInfo.IsMultiSeason)
                {
                    // Scene numbering is per-season, so it isn't meaningful for a pack spanning
                    // multiple seasons; apply the scene-mapping offset (if any) to every season instead.
                    var offset = mappedSeasonNumber - parsedGameInfo.SeasonNumbers.FirstOrDefault();

                    return parsedGameInfo.SeasonNumbers
                        .SelectMany(seasonNumber => _episodeService.GetEpisodesBySeason(series.Id, seasonNumber + offset))
                        .ToList();
                }

                if (series.UseSceneNumbering && sceneSource)
                {
                    var episodes = _episodeService.GetEpisodesBySceneSeason(series.Id, mappedSeasonNumber);

                    // If episodes were found by the scene season number return them, otherwise fallback to look-up by season number
                    if (episodes.Any())
                    {
                        return episodes;
                    }
                }

                return _episodeService.GetEpisodesBySeason(series.Id, mappedSeasonNumber);
            }

            if (parsedGameInfo.IsDaily)
            {
                var episodeInfo = GetDailyGame(series, parsedGameInfo.ReleaseDate, parsedGameInfo.DailyPart, searchCriteria);

                if (episodeInfo != null)
                {
                    return new List<Game> { episodeInfo };
                }

                return new List<Game>();
            }

            if (parsedGameInfo.IsAbsoluteNumbering)
            {
                return GetAbsoluteNumberedGames(series, parsedGameInfo, mappedSeasonNumber, sceneSource, searchCriteria);
            }

            if (parsedGameInfo.IsPossibleSceneSeasonSpecial)
            {
                var parsedSpecialEpisodeInfo = ParseSpecialEpisodeTitle(parsedGameInfo, parsedGameInfo.ReleaseTitle, series);

                if (parsedSpecialEpisodeInfo != null)
                {
                    // Use the season number and disable scene source since the season/episode numbers that were returned are not scene numbers
                    return GetStandardEpisodes(series, parsedSpecialEpisodeInfo, parsedSpecialEpisodeInfo.SeasonNumber.Value, false, searchCriteria);
                }
            }

            if (parsedGameInfo.Special && mappedSeasonNumber != 0)
            {
                return new List<Game>();
            }

            return GetStandardEpisodes(series, parsedGameInfo, mappedSeasonNumber, sceneSource, searchCriteria);
        }

        public ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedGameInfo, string releaseTitle, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null)
        {
            if (searchCriteria?.Series != null)
            {
                if (catalogId != 0 && catalogId == searchCriteria.Series.CatalogId)
                {
                    return ParseSpecialEpisodeTitle(parsedGameInfo, releaseTitle, searchCriteria.Series);
                }

                if (catalogId == 0 && externalId == 0 && legacyId.IsNullOrWhiteSpace())
                {
                    return ParseSpecialEpisodeTitle(parsedGameInfo, releaseTitle, searchCriteria.Series);
                }
            }

            var series = GetSeries(releaseTitle);

            if (series == null)
            {
                series = _seriesService.FindByTitleInexact(releaseTitle);
            }

            if (series == null && catalogId > 0)
            {
                series = _seriesService.FindByCatalogId(catalogId);
            }

            if (series == null)
            {
                _logger.Debug("No matching platform {0}", releaseTitle);
                return null;
            }

            return ParseSpecialEpisodeTitle(parsedGameInfo, releaseTitle, series);
        }

        public ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedGameInfo, string releaseTitle, Platform series)
        {
            // SxxE00 episodes are sometimes mapped via TheXEM, don't use episode title parsing in that case.
            if (parsedGameInfo != null && parsedGameInfo.IsPossibleSceneSeasonSpecial && series.UseSceneNumbering)
            {
                if (_episodeService.FindEpisodesBySceneNumbering(series.Id, parsedGameInfo.SeasonNumber.Value, 0).Any())
                {
                    return parsedGameInfo;
                }
            }

            // find special episode in series season 0
            var episode = _episodeService.FindEpisodeByTitle(series.Id, 0, releaseTitle);

            if (episode != null)
            {
                // create parsed info from tv episode
                var info = new ParsedGameInfo
                {
                    ReleaseTitle = releaseTitle,
                    SeriesTitle = series.Title,
                    SeriesTitleInfo = new SeriesTitleInfo
                        {
                            Title = series.Title
                        },
                    SeasonNumber = episode.RegionNumber,
                    EpisodeNumbers = new int[1] { episode.GameNumber },
                    FullSeason = false,
                    Quality = QualityParser.ParseQuality(releaseTitle),
                    ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(releaseTitle),
                    Languages = LanguageParser.ParseLanguages(releaseTitle),
                    Special = true
                };

                _logger.Debug("Found unlicensed game {0} for title '{1}'", info, releaseTitle);
                return info;
            }

            return null;
        }

        private FindPlatformResult FindSeries(ParsedGameInfo parsedGameInfo, int catalogId, SearchCriteriaBase searchCriteria)
        {
            Platform series = null;

            if (searchCriteria != null)
            {
                if (searchCriteria.Series.CleanOriginalTitle.IsNotNullOrWhiteSpace() &&
                    searchCriteria.Series.CleanOriginalTitle == parsedGameInfo.SeriesTitle.CleanSeriesTitle())
                {
                    return new FindPlatformResult(searchCriteria.Series, PlatformMatchType.Title);
                }

                if (searchCriteria.Series.CleanTitle == parsedGameInfo.SeriesTitle.CleanSeriesTitle())
                {
                    return new FindPlatformResult(searchCriteria.Series, PlatformMatchType.Title);
                }

                if (catalogId > 0 && catalogId == searchCriteria.Series.CatalogId)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching platform by catalog ID {0}, an alias may be needed for: {1}", catalogId, parsedGameInfo.SeriesTitle)
                           .Property("CatalogId", catalogId)
                           .Property("ParsedGameInfo", parsedGameInfo)
                           .WriteSentryWarn("CatalogIdMatch", catalogId.ToString(), parsedGameInfo.SeriesTitle)
                           .Log();

                    return new FindPlatformResult(searchCriteria.Series, PlatformMatchType.Id);
                }
            }

            var matchType = PlatformMatchType.Unknown;
            series = _seriesService.FindByTitle(parsedGameInfo.SeriesTitle);

            if (series != null)
            {
                matchType = PlatformMatchType.Title;
            }

            if (series == null && parsedGameInfo.SeriesTitleInfo.AllTitles != null)
            {
                series = GetSeriesByAllTitles(parsedGameInfo);
                matchType = PlatformMatchType.Title;
            }

            if (series == null && parsedGameInfo.SeriesTitleInfo.Year > 0)
            {
                series = _seriesService.FindByTitle(parsedGameInfo.SeriesTitleInfo.TitleWithoutYear, parsedGameInfo.SeriesTitleInfo.Year);
                matchType = PlatformMatchType.Title;

                if (series == null)
                {
                    series = GetSeriesAliasTitleAndYear(parsedGameInfo);
                    matchType = PlatformMatchType.Alias;
                }
            }

            if (series == null && catalogId > 0)
            {
                series = _seriesService.FindByCatalogId(catalogId);

                if (series != null)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching platform by catalog ID {0}, an alias may be needed for: {1}", catalogId, parsedGameInfo.SeriesTitle)
                           .Property("CatalogId", catalogId)
                           .Property("ParsedGameInfo", parsedGameInfo)
                           .WriteSentryWarn("CatalogIdMatch", catalogId.ToString(), parsedGameInfo.SeriesTitle)
                           .Log();

                    matchType = PlatformMatchType.Id;
                }
            }

            if (series == null)
            {
                _logger.Debug("No matching platform {0}", parsedGameInfo.SeriesTitle);
                return null;
            }

            return new FindPlatformResult(series, matchType);
        }

        private Game GetDailyGame(Platform series, string releaseDate, int? part, SearchCriteriaBase searchCriteria)
        {
            Game episodeInfo = null;

            if (searchCriteria != null)
            {
                episodeInfo = searchCriteria.Episodes.SingleOrDefault(
                    e => e.ReleaseDate == releaseDate);
            }

            if (episodeInfo == null)
            {
                episodeInfo = _episodeService.FindEpisode(series.Id, releaseDate, part);
            }

            return episodeInfo;
        }

        private List<Game> GetAbsoluteNumberedGames(Platform series, ParsedGameInfo parsedGameInfo, int seasonNumber, bool sceneSource, SearchCriteriaBase searchCriteria)
        {
            var result = new List<Game>();

            foreach (var absoluteEpisodeNumber in parsedGameInfo.AbsoluteEpisodeNumbers)
            {
                var episodes = new List<Game>();

                if (searchCriteria != null && searchCriteria.Episodes != null && searchCriteria.Episodes.Any())
                {
                    var match = searchCriteria.Episodes.FirstOrDefault(e =>
                        (e.AbsoluteGameNumber.HasValue && e.AbsoluteGameNumber.Value == absoluteEpisodeNumber) ||
                        e.GameNumber == absoluteEpisodeNumber);

                    if (match != null)
                    {
                        episodes.Add(match);
                    }
                }

                if (episodes.Empty())
                {
                    if (parsedGameInfo.Special)
                    {
                        var episode = _episodeService.FindEpisode(series.Id, 0, absoluteEpisodeNumber);
                        episodes.AddIfNotNull(episode);
                    }
                    else if (sceneSource)
                    {
                        if (parsedGameInfo.SeasonNumber > 1 && parsedGameInfo.EpisodeNumbers.Empty())
                        {
                            episodes = _episodeService.FindEpisodesBySceneNumbering(series.Id, parsedGameInfo.SeasonNumber.Value, absoluteEpisodeNumber) ?? new List<Game>();

                            if (episodes.Empty())
                            {
                                var episode = _episodeService.FindEpisode(series.Id, parsedGameInfo.SeasonNumber.Value, absoluteEpisodeNumber);
                                episodes.AddIfNotNull(episode);
                            }
                        }
                        else
                        {
                            episodes = _episodeService.FindEpisodesBySceneNumbering(series.Id, absoluteEpisodeNumber) ?? new List<Game>();

                            if (episodes.Count > 1)
                            {
                                episodes.Clear();
                            }
                        }
                    }
                }

                if (episodes.Empty())
                {
                    var episode = _episodeService.FindEpisode(series.Id, absoluteEpisodeNumber);
                    episodes.AddIfNotNull(episode);
                }

                foreach (var episode in episodes)
                {
                    _logger.Debug("Using absolute game number {0} for: {1} (Region {2}, Game {3})",
                                absoluteEpisodeNumber,
                                series.Title,
                                episode.RegionNumber,
                                episode.GameNumber);

                    result.Add(episode);
                }
            }

            return result;
        }

        private List<Game> GetStandardEpisodes(Platform series, ParsedGameInfo parsedGameInfo, int mappedSeasonNumber, bool sceneSource, SearchCriteriaBase searchCriteria)
        {
            var result = new List<Game>();

            if (parsedGameInfo.EpisodeNumbers == null)
            {
                return new List<Game>();
            }

            foreach (var episodeNumber in parsedGameInfo.EpisodeNumbers)
            {
                if (series.UseSceneNumbering && sceneSource)
                {
                    var episodes = new List<Game>();

                    if (!episodes.Any())
                    {
                        episodes = _episodeService.FindEpisodesBySceneNumbering(series.Id, mappedSeasonNumber, episodeNumber);
                    }

                    if (episodes != null && episodes.Any())
                    {
                        result.AddRange(episodes);
                        continue;
                    }
                }

                Game episodeInfo = null;

                if (searchCriteria != null)
                {
                    episodeInfo = searchCriteria.Episodes.FirstOrDefault(e => e.RegionNumber == mappedSeasonNumber && e.GameNumber == episodeNumber);
                }

                if (episodeInfo == null)
                {
                    episodeInfo = _episodeService.FindEpisode(series.Id, mappedSeasonNumber, episodeNumber);
                }

                if (episodeInfo != null)
                {
                    result.Add(episodeInfo);
                }
                else
                {
                    _logger.Debug("Unable to find {0}", parsedGameInfo);
                }
            }

            return result;
        }
    }
}
