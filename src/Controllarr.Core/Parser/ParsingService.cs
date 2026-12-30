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
        RemoteGame Map(ParsedGameInfo parsedEpisodeInfo, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null);
        RemoteGame Map(ParsedGameInfo parsedEpisodeInfo, Platform series);
        RemoteGame Map(ParsedGameInfo parsedEpisodeInfo, int seriesId, IEnumerable<int> episodeIds);
        List<Game> GetEpisodes(ParsedGameInfo parsedEpisodeInfo, Platform series, bool sceneSource, SearchCriteriaBase searchCriteria = null);
        ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedEpisodeInfo, string releaseTitle, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null);
        ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedEpisodeInfo, string releaseTitle, Platform series);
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
            var parsedEpisodeInfo = Parser.ParseTitle(title);

            if (parsedEpisodeInfo == null)
            {
                return _seriesService.FindByTitle(title);
            }

            var series = _seriesService.FindByTitle(parsedEpisodeInfo.SeriesTitle);

            if (series == null && parsedEpisodeInfo.SeriesTitleInfo.AllTitles != null)
            {
                series = GetSeriesByAllTitles(parsedEpisodeInfo);
            }

            if (series == null)
            {
                series = _seriesService.FindByTitle(parsedEpisodeInfo.SeriesTitleInfo.TitleWithoutYear,
                                                    parsedEpisodeInfo.SeriesTitleInfo.Year);
            }

            return series;
        }

        private Platform GetSeriesByAllTitles(ParsedGameInfo parsedEpisodeInfo)
        {
            var year = parsedEpisodeInfo.SeriesTitleInfo.Year;
            Platform foundSeries = null;
            int? foundCatalogId = null;

            // Match each title individually, they must all resolve to the same catalog ID
            foreach (var title in parsedEpisodeInfo.SeriesTitleInfo.AllTitles)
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
                    _logger.Trace("Title {0} both matches catalog ID {1} and {2}, no platform selected.", parsedEpisodeInfo.SeriesTitle, foundCatalogId, catalogId);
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

        private Platform GetSeriesAliasTitleAndYear(ParsedGameInfo parsedEpisodeInfo)
        {
            return null;
        }

        public RemoteGame Map(ParsedGameInfo parsedEpisodeInfo, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null)
        {
            return Map(parsedEpisodeInfo, catalogId, externalId, legacyId, null, searchCriteria);
        }

        public RemoteGame Map(ParsedGameInfo parsedEpisodeInfo, Platform series)
        {
            return Map(parsedEpisodeInfo, 0, 0, null, series, null);
        }

        public RemoteGame Map(ParsedGameInfo parsedEpisodeInfo, int seriesId, IEnumerable<int> episodeIds)
        {
            return new RemoteGame
                   {
                       ParsedEpisodeInfo = parsedEpisodeInfo,
                       Series = _seriesService.GetSeries(seriesId),
                       Episodes = _episodeService.GetEpisodes(episodeIds)
                   };
        }

        private RemoteGame Map(ParsedGameInfo parsedEpisodeInfo, int catalogId, int externalId, string legacyId, Platform series, SearchCriteriaBase searchCriteria)
        {
            var remoteEpisode = new RemoteGame
            {
                ParsedEpisodeInfo = parsedEpisodeInfo,
                MappedSeasonNumber = parsedEpisodeInfo.SeasonNumber
            };

            var sceneSource = true;

            if (series == null)
            {
                var seriesMatch = FindSeries(parsedEpisodeInfo, catalogId, searchCriteria);

                if (seriesMatch != null)
                {
                    series = seriesMatch.Series;
                    remoteEpisode.PlatformMatchType = seriesMatch.MatchType;
                }
            }

            if (series != null)
            {
                remoteEpisode.Series = series;

                // Non-official order doesn't support remapped season numbers, clearing it out
                if (series.SeasonType != SeasonType.Official)
                {
                    if (parsedEpisodeInfo.SeasonNumber.HasValue)
                    {
                        remoteEpisode.MappedSeasonNumber = parsedEpisodeInfo.SeasonNumber;
                    }

                    sceneSource = false;
                }

                if (remoteEpisode.MappedSeasonNumber.HasValue &&
                    ValidateParsedGameInfo.ValidateForPlatformType(parsedEpisodeInfo, series))
                {
                    remoteEpisode.Episodes = GetEpisodes(parsedEpisodeInfo, series, remoteEpisode.MappedSeasonNumber.Value, sceneSource, searchCriteria);
                }
            }

            remoteEpisode.Languages = parsedEpisodeInfo.Languages;

            if (remoteEpisode.Episodes == null)
            {
                remoteEpisode.Episodes = new List<Game>();
            }

            if (searchCriteria != null)
            {
                var requestedEpisodes = searchCriteria.Episodes.ToDictionaryIgnoreDuplicates(v => v.Id);
                remoteEpisode.EpisodeRequested = remoteEpisode.Episodes.Any(v => requestedEpisodes.ContainsKey(v.Id));
            }

            return remoteEpisode;
        }

        public List<Game> GetEpisodes(ParsedGameInfo parsedEpisodeInfo, Platform series, bool sceneSource, SearchCriteriaBase searchCriteria = null)
        {
            if (sceneSource)
            {
                var remoteEpisode = Map(parsedEpisodeInfo, 0, 0, null, series, searchCriteria);

                return remoteEpisode.Episodes;
            }

            if (!parsedEpisodeInfo.SeasonNumber.HasValue)
            {
                return new List<Game>();
            }

            return GetEpisodes(parsedEpisodeInfo, series, parsedEpisodeInfo.SeasonNumber.Value, sceneSource, searchCriteria);
        }

        private List<Game> GetEpisodes(ParsedGameInfo parsedEpisodeInfo, Platform series, int mappedSeasonNumber, bool sceneSource, SearchCriteriaBase searchCriteria)
        {
            if (parsedEpisodeInfo.FullSeason)
            {
                if (parsedEpisodeInfo.IsMultiSeason)
                {
                    // Scene numbering is per-season, so it isn't meaningful for a pack spanning
                    // multiple seasons; apply the scene-mapping offset (if any) to every season instead.
                    var offset = mappedSeasonNumber - parsedEpisodeInfo.SeasonNumbers.FirstOrDefault();

                    return parsedEpisodeInfo.SeasonNumbers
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

            if (parsedEpisodeInfo.IsDaily)
            {
                var episodeInfo = GetDailyGame(series, parsedEpisodeInfo.ReleaseDate, parsedEpisodeInfo.DailyPart, searchCriteria);

                if (episodeInfo != null)
                {
                    return new List<Game> { episodeInfo };
                }

                return new List<Game>();
            }

            if (parsedEpisodeInfo.IsAbsoluteNumbering)
            {
                return GetAbsoluteNumberedGames(series, parsedEpisodeInfo, mappedSeasonNumber, sceneSource, searchCriteria);
            }

            if (parsedEpisodeInfo.IsPossibleSceneSeasonSpecial)
            {
                var parsedSpecialEpisodeInfo = ParseSpecialEpisodeTitle(parsedEpisodeInfo, parsedEpisodeInfo.ReleaseTitle, series);

                if (parsedSpecialEpisodeInfo != null)
                {
                    // Use the season number and disable scene source since the season/episode numbers that were returned are not scene numbers
                    return GetStandardEpisodes(series, parsedSpecialEpisodeInfo, parsedSpecialEpisodeInfo.SeasonNumber.Value, false, searchCriteria);
                }
            }

            if (parsedEpisodeInfo.Special && mappedSeasonNumber != 0)
            {
                return new List<Game>();
            }

            return GetStandardEpisodes(series, parsedEpisodeInfo, mappedSeasonNumber, sceneSource, searchCriteria);
        }

        public ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedEpisodeInfo, string releaseTitle, int catalogId, int externalId, string legacyId, SearchCriteriaBase searchCriteria = null)
        {
            if (searchCriteria?.Series != null)
            {
                if (catalogId != 0 && catalogId == searchCriteria.Series.CatalogId)
                {
                    return ParseSpecialEpisodeTitle(parsedEpisodeInfo, releaseTitle, searchCriteria.Series);
                }

                if (catalogId == 0 && externalId == 0 && legacyId.IsNullOrWhiteSpace())
                {
                    return ParseSpecialEpisodeTitle(parsedEpisodeInfo, releaseTitle, searchCriteria.Series);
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

            return ParseSpecialEpisodeTitle(parsedEpisodeInfo, releaseTitle, series);
        }

        public ParsedGameInfo ParseSpecialEpisodeTitle(ParsedGameInfo parsedEpisodeInfo, string releaseTitle, Platform series)
        {
            // SxxE00 episodes are sometimes mapped via TheXEM, don't use episode title parsing in that case.
            if (parsedEpisodeInfo != null && parsedEpisodeInfo.IsPossibleSceneSeasonSpecial && series.UseSceneNumbering)
            {
                if (_episodeService.FindEpisodesBySceneNumbering(series.Id, parsedEpisodeInfo.SeasonNumber.Value, 0).Any())
                {
                    return parsedEpisodeInfo;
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

        private FindPlatformResult FindSeries(ParsedGameInfo parsedEpisodeInfo, int catalogId, SearchCriteriaBase searchCriteria)
        {
            Platform series = null;

            if (searchCriteria != null)
            {
                if (searchCriteria.Series.CleanOriginalTitle.IsNotNullOrWhiteSpace() &&
                    searchCriteria.Series.CleanOriginalTitle == parsedEpisodeInfo.SeriesTitle.CleanSeriesTitle())
                {
                    return new FindPlatformResult(searchCriteria.Series, PlatformMatchType.Title);
                }

                if (searchCriteria.Series.CleanTitle == parsedEpisodeInfo.SeriesTitle.CleanSeriesTitle())
                {
                    return new FindPlatformResult(searchCriteria.Series, PlatformMatchType.Title);
                }

                if (catalogId > 0 && catalogId == searchCriteria.Series.CatalogId)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching platform by catalog ID {0}, an alias may be needed for: {1}", catalogId, parsedEpisodeInfo.SeriesTitle)
                           .Property("CatalogId", catalogId)
                           .Property("ParsedGameInfo", parsedEpisodeInfo)
                           .WriteSentryWarn("CatalogIdMatch", catalogId.ToString(), parsedEpisodeInfo.SeriesTitle)
                           .Log();

                    return new FindPlatformResult(searchCriteria.Series, PlatformMatchType.Id);
                }
            }

            var matchType = PlatformMatchType.Unknown;
            series = _seriesService.FindByTitle(parsedEpisodeInfo.SeriesTitle);

            if (series != null)
            {
                matchType = PlatformMatchType.Title;
            }

            if (series == null && parsedEpisodeInfo.SeriesTitleInfo.AllTitles != null)
            {
                series = GetSeriesByAllTitles(parsedEpisodeInfo);
                matchType = PlatformMatchType.Title;
            }

            if (series == null && parsedEpisodeInfo.SeriesTitleInfo.Year > 0)
            {
                series = _seriesService.FindByTitle(parsedEpisodeInfo.SeriesTitleInfo.TitleWithoutYear, parsedEpisodeInfo.SeriesTitleInfo.Year);
                matchType = PlatformMatchType.Title;

                if (series == null)
                {
                    series = GetSeriesAliasTitleAndYear(parsedEpisodeInfo);
                    matchType = PlatformMatchType.Alias;
                }
            }

            if (series == null && catalogId > 0)
            {
                series = _seriesService.FindByCatalogId(catalogId);

                if (series != null)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching platform by catalog ID {0}, an alias may be needed for: {1}", catalogId, parsedEpisodeInfo.SeriesTitle)
                           .Property("CatalogId", catalogId)
                           .Property("ParsedGameInfo", parsedEpisodeInfo)
                           .WriteSentryWarn("CatalogIdMatch", catalogId.ToString(), parsedEpisodeInfo.SeriesTitle)
                           .Log();

                    matchType = PlatformMatchType.Id;
                }
            }

            if (series == null)
            {
                _logger.Debug("No matching platform {0}", parsedEpisodeInfo.SeriesTitle);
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

        private List<Game> GetAbsoluteNumberedGames(Platform series, ParsedGameInfo parsedEpisodeInfo, int seasonNumber, bool sceneSource, SearchCriteriaBase searchCriteria)
        {
            var result = new List<Game>();

            foreach (var absoluteEpisodeNumber in parsedEpisodeInfo.AbsoluteEpisodeNumbers)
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
                    if (parsedEpisodeInfo.Special)
                    {
                        var episode = _episodeService.FindEpisode(series.Id, 0, absoluteEpisodeNumber);
                        episodes.AddIfNotNull(episode);
                    }
                    else if (sceneSource)
                    {
                        if (parsedEpisodeInfo.SeasonNumber > 1 && parsedEpisodeInfo.EpisodeNumbers.Empty())
                        {
                            episodes = _episodeService.FindEpisodesBySceneNumbering(series.Id, parsedEpisodeInfo.SeasonNumber.Value, absoluteEpisodeNumber) ?? new List<Game>();

                            if (episodes.Empty())
                            {
                                var episode = _episodeService.FindEpisode(series.Id, parsedEpisodeInfo.SeasonNumber.Value, absoluteEpisodeNumber);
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

        private List<Game> GetStandardEpisodes(Platform series, ParsedGameInfo parsedEpisodeInfo, int mappedSeasonNumber, bool sceneSource, SearchCriteriaBase searchCriteria)
        {
            var result = new List<Game>();

            if (parsedEpisodeInfo.EpisodeNumbers == null)
            {
                return new List<Game>();
            }

            foreach (var episodeNumber in parsedEpisodeInfo.EpisodeNumbers)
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
                    _logger.Debug("Unable to find {0}", parsedEpisodeInfo);
                }
            }

            return result;
        }
    }
}
