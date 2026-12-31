using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Indexers;
using Controllarr.Core.Indexers.Lexaloffle;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.IndexerSearch
{
    public interface ISearchForReleases
    {
        Task<List<DownloadDecision>> EpisodeSearch(int gameId, bool userInvokedSearch, bool interactiveSearch);
        Task<List<DownloadDecision>> EpisodeSearch(Game episode, bool userInvokedSearch, bool interactiveSearch, Platform series = null);
        Task<List<DownloadDecision>> SeasonSearch(int platformId, int regionNumber, bool missingOnly, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch);
        Task<List<DownloadDecision>> SeasonSearch(int platformId, int regionNumber, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch);
        Task<List<DownloadDecision>> PlatformCollectionSearch(int platformId, bool userInvokedSearch, bool interactiveSearch);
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

        public async Task<List<DownloadDecision>> EpisodeSearch(int gameId, bool userInvokedSearch, bool interactiveSearch)
        {
            var episode = _episodeService.GetEpisode(gameId);

            return await EpisodeSearch(episode, userInvokedSearch, interactiveSearch);
        }

        public async Task<List<DownloadDecision>> EpisodeSearch(Game episode, bool userInvokedSearch, bool interactiveSearch, Platform series = null)
        {
            series ??= _seriesService.GetSeries(episode.PlatformId);

            return await SearchSingle(series, episode, false, userInvokedSearch, interactiveSearch);
        }

        public async Task<List<DownloadDecision>> SeasonSearch(int platformId, int regionNumber, bool missingOnly, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var episodes = _episodeService.GetEpisodesBySeason(platformId, regionNumber);

            if (missingOnly)
            {
                episodes = episodes.Where(e => !e.HasFile).ToList();
            }

            if (episodes.Count == 0)
            {
                _logger.Debug("No wanted games found for region {0}", regionNumber);
                return new List<DownloadDecision>();
            }

            return await SeasonSearch(platformId, regionNumber, episodes, monitoredOnly, userInvokedSearch, interactiveSearch);
        }

        public async Task<List<DownloadDecision>> SeasonSearch(int platformId, int regionNumber, List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, bool interactiveSearch)
        {
            var series = _seriesService.GetSeries(platformId);

            var mappings = GetSceneSeasonMappings(series, episodes);

            var downloadDecisions = new List<DownloadDecision>();

            foreach (var mapping in mappings)
            {
                if (mapping.Episodes.Count == 1)
                {
                    var searchSpec = Get<SingleEpisodeSearchCriteria>(series, mapping, monitoredOnly, userInvokedSearch, interactiveSearch);
                    searchSpec.RegionNumber = mapping.RegionNumber;
                    searchSpec.GameNumber = mapping.EpisodeMapping.GameNumber;

                    var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
                    downloadDecisions.AddRange(decisions);
                }
                else
                {
                    var searchSpec = Get<SeasonSearchCriteria>(series, mapping, monitoredOnly, userInvokedSearch, interactiveSearch);
                    searchSpec.RegionNumber = mapping.RegionNumber;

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

        public async Task<List<DownloadDecision>> PlatformCollectionSearch(int platformId, bool userInvokedSearch, bool interactiveSearch)
        {
            var series = _seriesService.GetSeries(platformId);
            var episodes = _episodeService.GetEpisodeBySeries(platformId) ?? new List<Game>();
            var terms = BuildPlatformCollectionSearchTerms(series);

            var searchSpec = new SeasonSearchCriteria
            {
                Series = series,
                RegionNumber = 0,
                IsPlatformCollectionSearch = true,
                SceneTitles = terms.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Episodes = episodes,
                MonitoredEpisodesOnly = false,
                UserInvokedSearch = userInvokedSearch,
                InteractiveSearch = interactiveSearch
            };

            var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
            var collectionDecisions = decisions.Where(IsCollectionPackage).ToList();
            return DeDupeDecisions(collectionDecisions);
        }

        private static bool IsCollectionPackage(DownloadDecision decision)
        {
            var remote = decision?.RemoteGame;
            if (remote == null)
            {
                return false;
            }

            return remote.ParsedGameInfo?.FullSeason == true ||
                   remote.ParsedRomInfo?.IsFullSetArchive == true ||
                   remote.Release?.ParsedRomInfo?.IsFullSetArchive == true;
        }

        private List<SceneSeasonMapping> GetSceneSeasonMappings(Platform series, List<Game> episodes)
        {
            var dict = new Dictionary<SceneSeasonMapping, SceneSeasonMapping>();

            // Group the episode by SceneSeasonNumber/RegionNumber, in 99% of cases this will result in 1 groupedEpisode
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
                        RegionNumber = episodeMapping.RegionNumber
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
                    RegionNumber = episode.RegionNumber,
                    GameNumber = episode.GameNumber,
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
                searchSpec.RegionNumber = mapping.RegionNumber;
                searchSpec.GameNumber = mapping.GameNumber;

                var decisions = await Dispatch(indexer => indexer.Fetch(searchSpec), searchSpec);
                downloadDecisions.AddRange(decisions);
            }

            return DeDupeDecisions(downloadDecisions);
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
            return decisions.GroupBy(d => d.RemoteGame.Release.Guid)
                .Select(d => d.OrderBy(v => v.Rejections.Count()).ThenBy(v => v.RemoteGame?.Release?.IndexerPriority ?? IndexerDefinition.DefaultPriority).First())
                .ToList();
        }
    }
}
