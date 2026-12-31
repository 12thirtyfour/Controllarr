using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Controllarr.Common.Extensions;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Indexers;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.IndexerSearchTests
{
    public class ReleaseSearchServiceFixture : CoreTest<ReleaseSearchService>
    {
        private Mock<IIndexer> _mockIndexer;
        private Platform _xemSeries;
        private List<Game> _xemEpisodes;

        [SetUp]
        public void SetUp()
        {
            _mockIndexer = Mocker.GetMock<IIndexer>();
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition { Id = 1 });
            _mockIndexer.SetupGet(s => s.SupportsSearch).Returns(true);

            Mocker.GetMock<IIndexerFactory>()
                  .Setup(s => s.AutomaticSearchEnabled(true))
                  .Returns(new List<IIndexer> { _mockIndexer.Object });

            Mocker.GetMock<IMakeDownloadDecision>()
                .Setup(s => s.GetSearchDecision(It.IsAny<List<Parser.Model.ReleaseInfo>>(), It.IsAny<SearchCriteriaBase>()))
                .Returns(new List<DownloadDecision>());

            _xemSeries = Builder<Platform>.CreateNew()
                .With(v => v.UseSceneNumbering = true)
                .With(v => v.Monitored = true)
                .Build();

            _xemEpisodes = new List<Game>();

            Mocker.GetMock<IPlatformService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            Mocker.GetMock<IGameService>()
                .Setup(v => v.GetEpisodesBySeason(_xemSeries.Id, It.IsAny<int>()))
                .Returns<int, int>((i, j) => _xemEpisodes.Where(d => d.RegionNumber == j).ToList());
        }

        private void WithEpisode(int regionNumber, int gameNumber, int? sceneSeasonNumber, int? sceneEpisodeNumber, string releaseDate = null)
        {
            var episode = Builder<Game>.CreateNew()
                .With(v => v.PlatformId == _xemSeries.Id)
                .With(v => v.Platform == _xemSeries)
                .With(v => v.RegionNumber, regionNumber)
                .With(v => v.GameNumber, gameNumber)
                .With(v => v.ReleaseDate = releaseDate ?? $"{2000 + regionNumber}-{(gameNumber % 12) + 1:00}-05")
                .With(v => v.ReleaseDateUtc = DateTime.ParseExact(v.ReleaseDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime())
                .With(v => v.Monitored = true)
                .Build();

            _xemEpisodes.Add(episode);
        }

        private void WithEpisodes()
        {
            // Season 1 maps to Scene Season 2 (one-to-one)
            WithEpisode(1, 12, 2, 3);
            WithEpisode(1, 13, 2, 4);

            // Season 2 maps to Scene Season 3 & 4 (one-to-one)
            WithEpisode(2, 1, 3, 11);
            WithEpisode(2, 2, 3, 12);
            WithEpisode(2, 3, 4, 11);
            WithEpisode(2, 4, 4, 12);

            // Season 3 maps to Scene Season 5 (partial)
            // Season 4 maps to Scene Season 5 & 6 (partial)
            WithEpisode(3, 1, 5, 11);
            WithEpisode(3, 2, 5, 12);
            WithEpisode(4, 1, 5, 13);
            WithEpisode(4, 2, 5, 14);
            WithEpisode(4, 3, 6, 11);
            WithEpisode(5, 1, 6, 12);

            // Season 7+ maps normally, so no mapping specified.
            WithEpisode(7, 1, null, null);
            WithEpisode(7, 2, null, null);
        }

        private List<SearchCriteriaBase> WatchForSearchCriteria()
        {
            var result = new List<SearchCriteriaBase>();

            _mockIndexer.Setup(v => v.Fetch(It.IsAny<SingleEpisodeSearchCriteria>()))
                .Callback<SingleEpisodeSearchCriteria>(s => result.Add(s))
                .ReturnsAsync(new List<Parser.Model.ReleaseInfo>());

            _mockIndexer.Setup(v => v.Fetch(It.IsAny<SeasonSearchCriteria>()))
                .Callback<SeasonSearchCriteria>(s => result.Add(s))
                .ReturnsAsync(new List<Parser.Model.ReleaseInfo>());

            return result;
        }

        [Test]
        public async Task Tags_IndexerTags_SeriesNoTags_IndexerNotIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1,
                Tags = new HashSet<int> { 3 }
            });

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<SingleEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task Tags_IndexerNoTags_SeriesTags_IndexerIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1
            });

            _xemSeries = Builder<Platform>.CreateNew()
                .With(v => v.UseSceneNumbering = true)
                .With(v => v.Monitored = true)
                .With(v => v.Tags = new HashSet<int> { 3 })
                .Build();

            Mocker.GetMock<IPlatformService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<SingleEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(1);
        }

        [Test]
        public async Task Tags_IndexerAndSeriesTagsMatch_IndexerIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1,
                Tags = new HashSet<int> { 1, 2, 3 }
            });

            _xemSeries = Builder<Platform>.CreateNew()
                .With(v => v.UseSceneNumbering = true)
                .With(v => v.Monitored = true)
                .With(v => v.Tags = new HashSet<int> { 3, 4, 5 })
                .Build();

            Mocker.GetMock<IPlatformService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<SingleEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(1);
        }

        [Test]
        public async Task Tags_IndexerAndSeriesTagsMismatch_IndexerNotIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1,
                Tags = new HashSet<int> { 1, 2, 3 }
            });

            _xemSeries = Builder<Platform>.CreateNew()
                .With(v => v.UseSceneNumbering = true)
                .With(v => v.Monitored = true)
                .With(v => v.Tags = new HashSet<int> { 4, 5, 6 })
                .Build();

            Mocker.GetMock<IPlatformService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<SingleEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task scene_seasonsearch_should_use_seasonnumber_if_no_scene_number_is_available()
        {
            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 7, false, false, true, false);

            var criteria = allCriteria.OfType<SeasonSearchCriteria>().ToList();

            criteria.Count.Should().Be(1);
            criteria[0].RegionNumber.Should().Be(7);
        }

        [Test]
        public async Task scene_seasonsearch_should_skip_search_if_no_episodes_after_filtering()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.RomFileId = 1);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, true, false, true, false);

            var criteria = allCriteria.OfType<SeasonSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task getscenenames_should_use_seasonnumber_if_no_scene_seasonnumber_is_available()
        {
            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 7, false, false, true, false);

            allCriteria.Should().HaveCount(1);
            allCriteria.First().Should().BeOfType<SeasonSearchCriteria>();
            allCriteria.First().As<SeasonSearchCriteria>().RegionNumber.Should().Be(7);
        }

        [Test]
        public async Task Should_dispatch_platform_wide_collection_search_criteria()
        {
            var series = new Controllarr.Core.Platforms.Platform
            {
                Id = 10,
                CatalogId = 1005,
                Title = "Nintendo 64",
                TitleSlug = "n64"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(v => v.GetSeries(10))
                .Returns(series);

            Mocker.GetMock<IGameService>()
                .Setup(v => v.GetEpisodeBySeries(10))
                .Returns(new List<Game>());

            var allCriteria = WatchForSearchCriteria();

            await Subject.PlatformCollectionSearch(10, true, false);

            allCriteria.Should().HaveCount(1);
            var criteria = allCriteria.First().Should().BeOfType<SeasonSearchCriteria>().Subject;
            criteria.IsPlatformCollectionSearch.Should().BeTrue();
            criteria.SceneTitles.Should().Contain(new[] { "Nintendo 64 complete", "Nintendo 64 romset", "@N64" });
            criteria.SceneTitles.Should().NotContain(new[] { "Nintendo 64", "N64" });
        }

        [Test]
        public void BuildPlatformCollectionSearchTerms_should_prune_and_tailor_terms_by_media_and_strategy()
        {
            var cartridgeTerms = Subject.BuildPlatformCollectionSearchTerms(new Platform
            {
                Id = 1,
                Title = "Super Nintendo Entertainment System",
                TitleSlug = "snes",
                CollectionStrategy = Controllarr.Core.Games.CollectionStrategy.OneGameOneRom
            });

            cartridgeTerms.Count.Should().BeLessThanOrEqualTo(10);
            cartridgeTerms.Should().Contain(t => t.Contains("1g1r", StringComparison.OrdinalIgnoreCase));
            cartridgeTerms.Should().Contain(t => t.Contains("no-intro", StringComparison.OrdinalIgnoreCase));
            cartridgeTerms.Should().NotContain(t => t.Contains("redump", StringComparison.OrdinalIgnoreCase));

            var discTerms = Subject.BuildPlatformCollectionSearchTerms(new Platform
            {
                Id = 2,
                Title = "Sony PlayStation 2",
                TitleSlug = "ps2",
                CollectionStrategy = Controllarr.Core.Games.CollectionStrategy.Preservationist
            });

            discTerms.Count.Should().BeLessThanOrEqualTo(10);
            discTerms.Should().Contain(t => t.Contains("redump", StringComparison.OrdinalIgnoreCase));
            discTerms.Should().NotContain(t => t.Contains("no-intro", StringComparison.OrdinalIgnoreCase));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task PlatformCollectionSearch_should_filter_out_single_rom_releases_and_keep_collection_packages_only(bool interactive)
        {
            var series = new Platform
            {
                Id = 10,
                CatalogId = 1005,
                Title = "Nintendo 64",
                TitleSlug = "n64"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(v => v.GetSeries(10))
                .Returns(series);

            Mocker.GetMock<IGameService>()
                .Setup(v => v.GetEpisodeBySeries(10))
                .Returns(new List<Game>());

            var singleRomDecision = new DownloadDecision(new Controllarr.Core.Parser.Model.RemoteGame
            {
                Release = new Controllarr.Core.Parser.Model.ReleaseInfo { Title = "Super Mario 64 (USA)" },
                ParsedGameInfo = new Controllarr.Core.Parser.Model.ParsedGameInfo { FullSeason = false }
            });

            var collectionPackDecision = new DownloadDecision(new Controllarr.Core.Parser.Model.RemoteGame
            {
                Release = new Controllarr.Core.Parser.Model.ReleaseInfo { Title = "Nintendo 64 No-Intro Complete Romset" },
                ParsedGameInfo = new Controllarr.Core.Parser.Model.ParsedGameInfo { FullSeason = true },
                ParsedRomInfo = new Controllarr.Core.Parser.Model.ParsedRomInfo { IsFullSetArchive = true }
            });

            WatchForSearchCriteria();

            Mocker.GetMock<IIndexerFactory>()
                .Setup(s => s.InteractiveSearchEnabled(true))
                .Returns(new List<IIndexer> { _mockIndexer.Object });

            Mocker.GetMock<Controllarr.Core.DecisionEngine.IMakeDownloadDecision>()
                .Setup(m => m.GetSearchDecision(It.IsAny<List<Controllarr.Core.Parser.Model.ReleaseInfo>>(), It.IsAny<Controllarr.Core.IndexerSearch.Definitions.SearchCriteriaBase>()))
                .Returns(new List<DownloadDecision> { singleRomDecision, collectionPackDecision });

            var results = await Subject.PlatformCollectionSearch(10, true, interactive);

            results.Should().ContainSingle();
            results[0].Should().BeSameAs(collectionPackDecision);
        }
    }
}
