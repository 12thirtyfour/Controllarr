using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Languages;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.ParserTests.ParsingServiceTests
{
    [TestFixture]
    public class MapFixture : TestBase<ParsingService>
    {
        private Platform _series;
        private List<Game> _episodes;
        private ParsedGameInfo _parsedEpisodeInfo;
        private SingleEpisodeSearchCriteria _singleEpisodeSearchCriteria;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateNew()
                .With(s => s.Title = "30 Stone")
                .With(s => s.CleanTitle = "stone")
                .With(s => s.SeasonType = SeasonType.Official)
                .Build();

            _episodes = Builder<Game>.CreateListOfSize(1)
                                        .All()
                                        .With(e => e.ReleaseDate = DateTime.Today.ToString(Game.RELEASE_DATE_FORMAT))
                                        .Build()
                                        .ToList();

            _parsedEpisodeInfo = new ParsedGameInfo
            {
                SeriesTitle = _series.Title,
                SeriesTitleInfo = new SeriesTitleInfo(),
                SeasonNumbers = [1],
                EpisodeNumbers = [1],
                Languages = [Language.English]
            };

            _singleEpisodeSearchCriteria = new SingleEpisodeSearchCriteria
            {
                Series = _series,
                EpisodeNumber = _episodes.First().GameNumber,
                SeasonNumber = _episodes.First().RegionNumber,
                Episodes = _episodes
            };
        }

        private void GivenMatchBySeriesTitle()
        {
            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByTitle(It.IsAny<string>()))
                  .Returns(_series);
        }

        private void GivenMatchByCatalogId()
        {
            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByCatalogId(It.IsAny<int>()))
                  .Returns(_series);
        }

        private void GivenParseResultSeriesDoesntMatchSearchCriteria()
        {
            _parsedEpisodeInfo.SeriesTitle = "Another Name";
        }

        [Test]
        public void should_lookup_series_by_name()
        {
            GivenMatchBySeriesTitle();

            Subject.Map(_parsedEpisodeInfo, _series.CatalogId, 0, null);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.FindByTitle(It.IsAny<string>()), Times.Once());
        }

        [Test]
        public void should_use_catalog_id_when_series_title_lookup_fails()
        {
            GivenMatchByCatalogId();

            Subject.Map(_parsedEpisodeInfo, _series.CatalogId, 0, null);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.FindByCatalogId(It.IsAny<int>()), Times.Once());
        }

        [Test]
        public void should_use_search_criteria_series_title()
        {
            GivenMatchBySeriesTitle();

            Subject.Map(_parsedEpisodeInfo, _series.CatalogId, 0, null, _singleEpisodeSearchCriteria);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.FindByTitle(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_FindByTitle_when_search_criteria_matching_fails()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            Subject.Map(_parsedEpisodeInfo, 10, 10, null, _singleEpisodeSearchCriteria);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.FindByTitle(It.IsAny<string>()), Times.Once());
        }

        [Test]
        public void should_FindByTitle_using_year_when_FindByTitle_matching_fails()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            _parsedEpisodeInfo.SeriesTitleInfo = new SeriesTitleInfo
            {
                Title = "Series Title 2017",
                TitleWithoutYear = "Series Title",
                Year = 2017
            };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByTitle(_parsedEpisodeInfo.SeriesTitleInfo.TitleWithoutYear, _parsedEpisodeInfo.SeriesTitleInfo.Year))
                  .Returns(_series);

            Subject.Map(_parsedEpisodeInfo, 10, 10, null, _singleEpisodeSearchCriteria);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.FindByTitle(It.IsAny<string>(), It.IsAny<int>()), Times.Once());
        }

        [Test]
        public void should_FindByCatalogId_when_search_criteria_and_FindByTitle_matching_fails()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            Subject.Map(_parsedEpisodeInfo, 10, 10, null, _singleEpisodeSearchCriteria);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.FindByCatalogId(It.IsAny<int>()), Times.Once());
        }

        [Test]
        public void should_use_year_when_looking_up_by_all_titles_in_release_title()
        {
            var alias = "Series Alias";
            var title = "Series Title";

            _parsedEpisodeInfo.SeriesTitle = $"Series Title AKA Series Alias {_series.Year}";
            _parsedEpisodeInfo.SeriesTitleInfo.AllTitles = [
                title,
                alias
            ];
            _parsedEpisodeInfo.SeriesTitleInfo.Year = _series.Year;

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.FindByTitle(title, _series.Year))
                .Returns(_series);

            var result = Subject.Map(_parsedEpisodeInfo, 0, 0, "", null);

            result.Series.Should().Be(_series);
        }

        [Test]
        public void should_use_title_with_year_when_looking_up_by_all_titles_in_release_title()
        {
            var alias = "Series Alias";
            var title = "Series Title";

            _parsedEpisodeInfo.SeriesTitle = $"Series Title AKA Series Alias {_series.Year}";
            _parsedEpisodeInfo.SeriesTitleInfo.AllTitles = [
                title,
                alias
            ];
            _parsedEpisodeInfo.SeriesTitleInfo.Year = _series.Year;

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.FindByTitle($"{title} {_series.Year}"))
                .Returns(_series);

            var result = Subject.Map(_parsedEpisodeInfo, 0, 0, "", null);

            result.Series.Should().Be(_series);
        }
    }
}
