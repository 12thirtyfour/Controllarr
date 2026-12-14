using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Lexaloffle;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.IndexerSearch
{
    public interface ISearchForReleases
    {
        Task<List<DownloadDecision>> EpisodeSearch(int episodeId, bool userInvokedSearch, bool interactiveSearch);
        Task<List<DownloadDecision>> EpisodeSearch(Game episode, bool userInvokedSearch, bool interactiveSearch);
        Task<List<DownloadDecision>> SeasonSearch(int seriesId, int seasonNumber, bool missingOnly, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch);
        Task<List<DownloadDecision>> SeasonSearch(int seriesId, int seasonNumber, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch);
        Task<List<DownloadDecision>> PlatformCollectionSearch(int seriesId, bool userInvokedSearch, bool interactiveSearch);
    }

    public class ReleaseSearchService : ISearchForReleases
    {
        private readonly IIndexerFactory _indexerFactory;
        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly IMakeDownloadDecision _makeDownloadDecision;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly ILexaloffleSearchService _lexaloffleSearchService;
        private readonly Logger _logger;

        public ReleaseSearchService(IIndexerFactory indexerFactory,
                                IPlatformService seriesService,
                                IGameService episodeService,
                                IMakeDownloadDecision makeDownloadDecision,
                                Logger logger,
                                IGameCatalogService gameCatalogService = null,
                                ILexaloffleSearchService lexaloffleSearchService = null)
        {
            _indexerFactory = indexerFactory;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _makeDownloadDecision = makeDownloadDecision;
            _gameCatalogService = gameCatalogService;
            _lexaloffleSearchService = lexaloffleSearchService;
            _logger = logger;
        }

        public async Task<List<DownloadDecision>> EpisodeSearch(int episodeId, bool userInvokedSearch, bool interactiveSearch)
        {
            var episode = _episodeService.GetEpisode(episodeId);

            return await EpisodeSearch(episode, userInvokedSearch, interactiveSearch);
        }

        public async Task<List<DownloadDecision>> EpisodeSearch(Game episode, bool userInvokedSearch, bool interactiveSearch)
        {
            var series = _seriesService.GetSeries(episode.PlatformId);

            if (series.SeriesType == SeriesTypes.Daily && !string.IsNullOrWhiteSpace(episode.ReleaseDate))
            {
                return await SearchDaily(series, episode, false, userInvokedSearch, interactiveSearch);
            }

            if (series.SeriesType == SeriesTypes.Anime)
            {
                if (episode.RegionNumber == 0 &&
                    episode.AbsoluteGameNumber == null)
                {
                    // Search for special episodes in season 0 that don't have absolute episode numbers
                    return await SearchSpecial(series, new List<Game> { episode }, false, userInvokedSearch, interactiveSearch);
                }

                return await SearchAnime(series, episode, false, userInvokedSearch, interactiveSearch);
            }

            return await SearchSingle(series, episode, false, userInvokedSearch, interactiveSearch);
        }

        public async Task<List<DownloadDecision>> SeasonSearch(int seriesId, int seasonNumber, bool missingOnly, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var episodes = _episodeService.GetEpisodesBySeason(seriesId, seasonNumber);

            if (missingOnly)
            {
                episodes = episodes.Where(e => !e.HasFile).ToList();
            }

            if (episodes.Count == 0)
            {
                _logger.Debug("No wanted games found for region {0}", seasonNumber);
                return new List<DownloadDecision>();
            }

            return await SeasonSearch(seriesId, seasonNumber, episodes, monitoredOnly, userInvokedSearch, interactiveSearch);
        }

        public async Task<List<DownloadDecision>> SeasonSearch(int seriesId, int seasonNumber, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var series = _seriesService.GetSeries(seriesId);

            if (series.SeriesType == SeriesTypes.Anime)
            {
                return await SearchAnimeSeason(series, episodes, monitoredOnly, userInvokedSearch, interactiveSearch);
            }

            if (series.SeriesType == SeriesTypes.Daily)
            {
                return await SearchDailySeason(series, episodes, monitoredOnly, userInvokedSearch, interactiveSearch);
            }

            var mappings = GetSceneSeasonMappings(series, episodes);

            var downloadDecisions = new List<DownloadDecision>();

            foreach (var mapping in mappings)
            {
                if (mapping.SeasonNumber == 0)
                {
                    // search for special episodes in season 0
                    downloadDecisions.AddRange(await SearchSpecial(series, mapping.Episodes, monitoredOnly, userInvokedSearch, interactiveSearch));
                    continue;
                }

                if (mapping.Episodes.Count == 1)
                {
                    var searchSpec = Get<SingleEpisodeSearchCriteria>(series, mapping, monitoredOnly, userInvokedSearch, interactiveSearch);
                    searchSpec.SeasonNumber = mapping.SeasonNumber;
                    searchSpec.EpisodeNumber = mapping.EpisodeMapping.EpisodeNumber;

                    var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
                    downloadDecisions.AddRange(decisions);
                }
                else
                {
                    var searchSpec = Get<SeasonSearchCriteria>(series, mapping, monitoredOnly, userInvokedSearch, interactiveSearch);
                    searchSpec.SeasonNumber = mapping.SeasonNumber;

                    var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
                    downloadDecisions.AddRange(decisions);
                }
            }

            return DeDupeDecisions(downloadDecisions);
        }

        public List<string> BuildPlatformCollectionSearchTerms(Platform series)
        {
            var terms = new List<string>();
            if (series == null)
            {
                return terms;
            }

            var platformName = series.Title;
            var shortName = string.Empty;
            var libretroName = string.Empty;
            var aliases = new List<string>();

            if (_gameCatalogService != null &&
                (_gameCatalogService.TryGetPlatformEntry(series.CatalogId, out var entry) ||
                 _gameCatalogService.TryGetPlatformEntryBySlug(series.TitleSlug, out entry)))
            {
                shortName = entry.ShortName ?? string.Empty;
                libretroName = entry.LibretroSystemName ?? string.Empty;
                if (entry.Aliases != null)
                {
                    aliases.AddRange(entry.Aliases);
                }
            }

            if (string.IsNullOrWhiteSpace(shortName) && !string.IsNullOrWhiteSpace(series.TitleSlug))
            {
                shortName = series.TitleSlug.ToUpperInvariant();
            }

            var isDisc = Games.PlatformCatalogService.IsDiscBasedPlatform(series.TitleSlug, series.Title);
            var is1G1R = series.CollectionStrategy != Games.CollectionStrategy.Preservationist;

            if (!string.IsNullOrWhiteSpace(libretroName))
            {
                terms.Add($"[{libretroName}");
            }

            if (string.Equals(series.TitleSlug, "nes", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(shortName, "NES", StringComparison.OrdinalIgnoreCase))
            {
                terms.Add("@NES2.0");
                terms.Add("@NES");
            }
            else if (!string.IsNullOrWhiteSpace(shortName))
            {
                terms.Add($"@{shortName}");
            }

            if (isDisc)
            {
                terms.Add($"{platformName} redump");
                if (!string.IsNullOrWhiteSpace(shortName))
                {
                    terms.Add($"{shortName} redump");
                    terms.Add($"{shortName} romset");
                }

                terms.Add($"{platformName} complete");
                terms.Add($"{platformName} collection");
            }
            else
            {
                if (is1G1R)
                {
                    terms.Add($"{platformName} 1g1r");
                }

                terms.Add($"{platformName} no-intro");

                if (!string.IsNullOrWhiteSpace(shortName))
                {
                    terms.Add($"{shortName} romset");
                    if (is1G1R)
                    {
                        terms.Add($"{shortName} 1g1r");
                    }

                    terms.Add($"{shortName} no-intro");
                }

                terms.Add($"{platformName} romset");
                terms.Add($"{platformName} complete");
                terms.Add($"{platformName} collection");

                if (!string.IsNullOrWhiteSpace(shortName))
                {
                    terms.Add($"{shortName} complete");
                }
            }

            foreach (var alias in aliases.Take(2))
            {
                if (!string.IsNullOrWhiteSpace(alias) && alias.Length > 2)
                {
                    terms.Add(isDisc ? $"{alias} redump" : $"{alias} no-intro");
                    terms.Add($"{alias} romset");
                }
            }

            return terms.Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
        }

        public async Task<List<DownloadDecision>> PlatformCollectionSearch(int seriesId, bool userInvokedSearch, bool interactiveSearch)
        {
            var series = _seriesService.GetSeries(seriesId);
            var episodes = _episodeService.GetEpisodeBySeries(seriesId) ?? new List<Game>();
            var terms = BuildPlatformCollectionSearchTerms(series);

            var searchSpec = new SeasonSearchCriteria
            {
                Series = series,
                SeasonNumber = 0,
                IsPlatformCollectionSearch = true,
                SceneTitles = terms.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Episodes = episodes,
                MonitoredEpisodesOnly = false,
                UserInvokedSearch = userInvokedSearch,
                InteractiveSearch = interactiveSearch
            };

            var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
            return DeDupeDecisions(decisions);
        }

        private List<SceneSeasonMapping> GetSceneSeasonMappings(Platform series, List<Game> episodes)
        {
            var dict = new Dictionary<SceneSeasonMapping, SceneSeasonMapping>();

            // Group the episode by SceneSeasonNumber/SeasonNumber, in 99% of cases this will result in 1 groupedEpisode
            var groupedEpisodes = episodes.ToLookup(v => (v.RegionNumber * 100000) + v.RegionNumber);

            foreach (var groupedEpisode in groupedEpisodes)
            {
                var episodeMappings = GetSceneEpisodeMappings(series, groupedEpisode.First());

                foreach (var episodeMapping in episodeMappings)
                {
                    var seasonMapping = new SceneSeasonMapping
                    {
                        Episodes = groupedEpisode.ToList(),
                        EpisodeMapping = episodeMapping,
                        SceneTitles = episodeMapping.SceneTitles,
                        SeasonSceneTitles = episodeMapping.SeasonSceneTitles,
                        SearchMode = episodeMapping.SearchMode,
                        SeasonNumber = episodeMapping.SeasonNumber
                    };

                    if (dict.TryGetValue(seasonMapping, out var existing))
                    {
                        existing.Episodes.AddRange(seasonMapping.Episodes);
                        existing.SceneTitles.AddRange(seasonMapping.SceneTitles);
                        existing.SeasonSceneTitles.AddRange(seasonMapping.SeasonSceneTitles);
                    }
                    else
                    {
                        dict[seasonMapping] = seasonMapping;
                    }
                }
            }

            foreach (var item in dict)
            {
                item.Value.Episodes = item.Value.Episodes.Distinct().ToList();
                item.Value.SceneTitles = item.Value.SceneTitles.Distinct(StringComparer.InvariantCultureIgnoreCase).ToList();
                item.Value.SeasonSceneTitles = item.Value.SeasonSceneTitles.Distinct(StringComparer.InvariantCultureIgnoreCase).ToList();
            }

            return dict.Values.ToList();
        }

        private List<SceneEpisodeMapping> GetSceneEpisodeMappings(Platform series, Game episode)
        {
            var globalTitles = new List<string>();
            if (!string.IsNullOrWhiteSpace(episode?.Title))
            {
                globalTitles.Add(episode.Title);
            }
            else if (!string.IsNullOrWhiteSpace(series?.Title))
            {
                globalTitles.Add(series.Title);
            }

            return new List<SceneEpisodeMapping>
            {
                new SceneEpisodeMapping
                {
                    Episode = episode,
                    SearchMode = SearchMode.Default,
                    SceneTitles = globalTitles,
                    SeasonSceneTitles = new List<string>(),
                    SeasonNumber = episode.RegionNumber,
                    EpisodeNumber = episode.GameNumber,
                    AbsoluteEpisodeNumber = episode.AbsoluteGameNumber
                }
            };
        }

        private async Task<List<DownloadDecision>> SearchSingle(Platform series, Game episode, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var mappings = GetSceneEpisodeMappings(series, episode);

            var downloadDecisions = new List<DownloadDecision>();

            foreach (var mapping in mappings)
            {
                var searchSpec = Get<SingleEpisodeSearchCriteria>(series, mapping, monitoredOnly, userInvokedSearch, interactiveSearch);
                searchSpec.SeasonNumber = mapping.SeasonNumber;
                searchSpec.EpisodeNumber = mapping.EpisodeNumber;

                var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
                downloadDecisions.AddRange(decisions);
            }

            return DeDupeDecisions(downloadDecisions);
        }

        private async Task<List<DownloadDecision>> SearchDaily(Platform series, Game episode, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var airDate = DateTime.ParseExact(episode.ReleaseDate, Game.RELEASE_DATE_FORMAT, CultureInfo.InvariantCulture);
            var searchSpec = Get<DailyEpisodeSearchCriteria>(series, new List<Game> { episode }, monitoredOnly, userInvokedSearch, interactiveSearch);
            searchSpec.AirDate = airDate;

            var downloadDecisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);

            return DeDupeDecisions(downloadDecisions);
        }

        private async Task<List<DownloadDecision>> SearchAnime(Platform series, Game episode, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch, bool isSeasonSearch = false)
        {
            var searchSpec = Get<AnimeEpisodeSearchCriteria>(series, new List<Game> { episode }, monitoredOnly, userInvokedSearch, interactiveSearch);

            searchSpec.IsSeasonSearch = isSeasonSearch;

            searchSpec.SeasonNumber = episode.RegionNumber;
            searchSpec.EpisodeNumber = episode.GameNumber;
            searchSpec.AbsoluteEpisodeNumber = episode.AbsoluteGameNumber ?? 0;

            var downloadDecisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);

            return DeDupeDecisions(downloadDecisions);
        }

        private async Task<List<DownloadDecision>> SearchSpecial(Platform series, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var downloadDecisions = new List<DownloadDecision>();

            var searchSpec = Get<SpecialEpisodeSearchCriteria>(series, episodes, monitoredOnly, userInvokedSearch, interactiveSearch);

            // build list of queries for each episode in the form: "<series> <episode-title>"
            searchSpec.EpisodeQueryTitles = episodes.Where(e => !string.IsNullOrWhiteSpace(e.Title))
                                                    .Where(e => interactiveSearch || !monitoredOnly || e.Monitored)
                                                    .SelectMany(e => searchSpec.CleanSceneTitles.Select(title => title + " " + SearchCriteriaBase.GetCleanSceneTitle(e.Title)))
                                                    .Distinct(StringComparer.InvariantCultureIgnoreCase)
                                                    .ToArray();

            downloadDecisions.AddRange(await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec));

            // Search for each episode by season/episode number as well
            foreach (var episode in episodes)
            {
                // Episode needs to be monitored if it's not an interactive search
                if (!interactiveSearch && monitoredOnly && !episode.Monitored)
                {
                    continue;
                }

                downloadDecisions.AddRange(await SearchSingle(series, episode, monitoredOnly, userInvokedSearch, interactiveSearch));
            }

            return DeDupeDecisions(downloadDecisions);
        }

        private async Task<List<DownloadDecision>> SearchAnimeSeason(Platform series, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var downloadDecisions = new List<DownloadDecision>();

            // Episode needs to be monitored if it's not an interactive search
            // and Ensure episode has an airdate and has already aired
            var episodesToSearch = episodes
                .Where(ep => interactiveSearch || !monitoredOnly || ep.Monitored)
                .Where(ep => ep.ReleaseDateUtc.HasValue && ep.ReleaseDateUtc.Value.Before(DateTime.UtcNow))
                .ToList();

            var seasonEpisodes = episodes.Select(e => e.RegionNumber).Distinct()
                .SelectMany(seasonNumber => _episodeService.GetEpisodesBySeason(series.Id, seasonNumber))
                .ToList();

            var allEpisodesAiredOrAiringSoon = seasonEpisodes.All(ep => ep.ReleaseDateUtc.HasValue && !ep.ReleaseDateUtc.Value.After(DateTime.UtcNow.AddHours(24)));

            var seasonMappings = GetSceneSeasonMappings(series, episodesToSearch);

            var seasonsToSearch = seasonMappings
                .GroupBy(ep => ep.SeasonNumber)
                .Select(epList => epList.First())
                .ToList();

            foreach (var season in seasonsToSearch)
            {
                var searchSpec = Get<AnimeSeasonSearchCriteria>(series, season, monitoredOnly, userInvokedSearch, interactiveSearch);
                searchSpec.SeasonNumber = season.SeasonNumber;

                searchSpec.SceneTitles = seasonMappings
                    .Where(m => m.SeasonNumber == season.SeasonNumber)
                    .SelectMany(m => m.SceneTitles)
                    .Distinct(StringComparer.InvariantCultureIgnoreCase)
                    .ToList();

                searchSpec.SeasonSceneTitles = seasonMappings
                    .Where(m => m.SeasonNumber == season.SeasonNumber)
                    .SelectMany(m => m.SeasonSceneTitles)
                    .Distinct(StringComparer.InvariantCultureIgnoreCase)
                    .ToList();

                var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
                downloadDecisions.AddRange(decisions);
            }

            foreach (var episode in episodesToSearch.Where(ep => !allEpisodesAiredOrAiringSoon))
            {
                downloadDecisions.AddRange(await SearchAnime(series, episode, monitoredOnly, userInvokedSearch, interactiveSearch, true));
            }

            return DeDupeDecisions(downloadDecisions);
        }

        private async Task<List<DownloadDecision>> SearchDailySeason(Platform series, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var downloadDecisions = new List<DownloadDecision>();

            // Episode needs to be monitored if it's not an interactive search
            // and Ensure episode has an airdate
            var episodesToSearch = episodes
                .Where(ep => interactiveSearch || !monitoredOnly || ep.Monitored)
                .Where(ep => ep.ReleaseDate.IsNotNullOrWhiteSpace())
                .ToList();

            foreach (var yearGroup in episodesToSearch.GroupBy(v => DateTime.ParseExact(v.ReleaseDate, Game.RELEASE_DATE_FORMAT, CultureInfo.InvariantCulture).Year))
            {
                var yearEpisodes = yearGroup.ToList();

                if (yearEpisodes.Count > 1)
                {
                    var searchSpec = Get<DailySeasonSearchCriteria>(series, yearEpisodes, monitoredOnly, userInvokedSearch, interactiveSearch);
                    searchSpec.Year = yearGroup.Key;

                    downloadDecisions.AddRange(await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec));
                }
                else
                {
                    downloadDecisions.AddRange(await SearchDaily(series, yearEpisodes.First(), monitoredOnly, userInvokedSearch, interactiveSearch));
                }
            }

            return DeDupeDecisions(downloadDecisions);
        }

        private TSpec Get<TSpec>(Platform series, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
            where TSpec : SearchCriteriaBase, new()
        {
            var spec = new TSpec();

            spec.Series = series;
            spec.SceneTitles = new List<string> { series.Title };

            spec.Episodes = episodes;
            spec.MonitoredEpisodesOnly = monitoredOnly;
            spec.UserInvokedSearch = userInvokedSearch;
            spec.InteractiveSearch = interactiveSearch;

            if (!spec.SceneTitles.Contains(series.Title, StringComparer.InvariantCultureIgnoreCase))
            {
                spec.SceneTitles.Add(series.Title);
            }

            return spec;
        }

        private TSpec Get<TSpec>(Platform series, SceneEpisodeMapping mapping, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
            where TSpec : SearchCriteriaBase, new()
        {
            var spec = new TSpec();

            spec.Series = series;
            spec.SceneTitles = mapping.SceneTitles;
            spec.SearchMode = mapping.SearchMode;

            spec.Episodes = new List<Game> { mapping.Episode };
            spec.MonitoredEpisodesOnly = monitoredOnly;
            spec.UserInvokedSearch = userInvokedSearch;
            spec.InteractiveSearch = interactiveSearch;

            return spec;
        }

        private TSpec Get<TSpec>(Platform series, SceneSeasonMapping mapping, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
            where TSpec : SearchCriteriaBase, new()
        {
            var spec = new TSpec();

            spec.Series = series;
            spec.SceneTitles = mapping.SceneTitles;
            spec.SearchMode = mapping.SearchMode;

            spec.Episodes = mapping.Episodes;
            spec.MonitoredEpisodesOnly = monitoredOnly;
            spec.UserInvokedSearch = userInvokedSearch;
            spec.InteractiveSearch = interactiveSearch;

            return spec;
        }

        private async Task<List<DownloadDecision>> Dispatch(Func<IIndexer, Task<IList<ReleaseInfo>>> searchAction, SearchCriteriaBase criteriaBase)
        {
            var indexers = criteriaBase.InteractiveSearch ?
                _indexerFactory.InteractiveSearchEnabled() :
                _indexerFactory.AutomaticSearchEnabled();

            // Filter indexers to untagged indexers and indexers with intersecting tags
            indexers = indexers.Where(i => i.Definition.Tags.Empty() || i.Definition.Tags.Intersect(criteriaBase.Series.Tags).Any()).ToList();

            _logger.ProgressInfo("Searching indexers for {0}. {1} active indexers", criteriaBase, indexers.Count);

            var tasks = indexers.Select(indexer => DispatchIndexer(searchAction, indexer, criteriaBase));

            var batch = await Task.WhenAll(tasks);

            var reports = batch.SelectMany(x => x).ToList();

            if (_lexaloffleSearchService != null)
            {
                var lexaloffleReports = await _lexaloffleSearchService.SearchAsync(criteriaBase);
                if (lexaloffleReports != null && lexaloffleReports.Count > 0)
                {
                    reports.AddRange(lexaloffleReports);
                }
            }

            _logger.ProgressDebug("Total of {0} releases were found for {1} from {2} indexers", reports.Count, criteriaBase, indexers.Count);

            // Update the last search time for all episodes if at least 1 indexer was searched.
            if (indexers.Any())
            {
                var lastSearchTime = DateTime.UtcNow;
                _logger.Debug("Setting last search time to: {0}", lastSearchTime);

                criteriaBase.Episodes.ForEach(e => e.LastSearchTime = lastSearchTime);
                _episodeService.UpdateLastSearchTime(criteriaBase.Episodes);
            }

            return _makeDownloadDecision.GetSearchDecision(reports, criteriaBase).ToList();
        }

        private async Task<IList<ReleaseInfo>> DispatchIndexer(Func<IIndexer, Task<IList<ReleaseInfo>>> searchAction, IIndexer indexer, SearchCriteriaBase criteriaBase)
        {
            try
            {
                return await searchAction(indexer);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error while searching for {0}", criteriaBase);
            }

            return Array.Empty<ReleaseInfo>();
        }

        private List<DownloadDecision> DeDupeDecisions(List<DownloadDecision> decisions)
        {
            // De-dupe reports by guid so duplicate results aren't returned. Pick the one with the least rejections and higher indexer priority.
            return decisions.GroupBy(d => d.RemoteEpisode.Release.Guid)
                .Select(d => d.OrderBy(v => v.Rejections.Count()).ThenBy(v => v.RemoteEpisode?.Release?.IndexerPriority ?? IndexerDefinition.DefaultPriority).First())
                .ToList();
        }
    }
}
