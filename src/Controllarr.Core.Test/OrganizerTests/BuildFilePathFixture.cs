using System.Linq;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.OrganizerTests
{
    [TestFixture]

    public class BuildFilePathFixture : CoreTest<FileNameBuilder>
    {
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _namingConfig = NamingConfig.Default;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);
        }

        [Test]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, true, "Season {season:00}", @"C:\Test\30 Rock\Season 01\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, true, "Season {season}", @"C:\Test\30 Rock\Season 1\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, false, "Season {season:00}", @"C:\Test\30 Rock\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, false, "Season {season}", @"C:\Test\30 Rock\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, true, "ReallyUglyRegionFolder {season}", @"C:\Test\30 Rock\ReallyUglyRegionFolder 1\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S00E05 - Episode Title", 0, true, "Season {season}", @"C:\Test\30 Rock\MySpecials\30 Rock - S00E05 - Episode Title.mkv")]
        public void CalculateFilePath_RegionFolder_SingleNumber(string filename, int regionNumber, bool useRegionFolder, string regionFolderFormat, string expectedPath)
        {
            var fakeEpisodes = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(s => s.Title = "Episode Title")
                .With(s => s.RegionNumber = regionNumber)
                .With(s => s.GameNumber = 5)
                .Build().ToList();
            var fakeSeries = Builder<Platform>.CreateNew()
                .With(s => s.Title = "30 Rock")
                .With(s => s.Path = @"C:\Test\30 Rock".AsOsAgnostic())
                .With(s => s.RegionFolder = useRegionFolder)
                .With(s => s.SeriesType = SeriesTypes.Standard)
                .Build();
            var fakeEpisodeFile = Builder<RomFile>.CreateNew()
                .With(s => s.SceneName = filename)
                .Build();

            _namingConfig.RegionFolderFormat = regionFolderFormat;
            _namingConfig.SpecialsFolderFormat = "MySpecials";

            Subject.BuildFilePath(fakeEpisodes, fakeSeries, fakeEpisodeFile, ".mkv").Should().Be(expectedPath.AsOsAgnostic());
        }

        [Test]
        public void should_clean_season_folder_when_it_contains_illegal_characters_in_series_title()
        {
            var filename = @"S01E05 - Episode Title";
            var regionNumber = 1;
            var expectedPath = @"C:\Test\NCIS - Los Angeles\NCIS - Los Angeles Season 1\S01E05 - Episode Title.mkv";

            var fakeEpisodes = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(s => s.Title = "Episode Title")
                .With(s => s.RegionNumber = regionNumber)
                .With(s => s.GameNumber = 5)
                .Build().ToList();
            var fakeSeries = Builder<Platform>.CreateNew()
                .With(s => s.Title = "NCIS: Los Angeles")
                .With(s => s.Path = @"C:\Test\NCIS - Los Angeles".AsOsAgnostic())
                .With(s => s.RegionFolder = true)
                .With(s => s.SeriesType = SeriesTypes.Standard)
                .Build();
            var fakeEpisodeFile = Builder<RomFile>.CreateNew()
                .With(s => s.SceneName = filename)
                .Build();

            _namingConfig.RegionFolderFormat = "{Series Title} Season {season:0}";

            Subject.BuildFilePath(fakeEpisodes, fakeSeries, fakeEpisodeFile, ".mkv").Should().Be(expectedPath.AsOsAgnostic());
        }

        [Test]
        public void should_organize_single_disc_and_multi_disc_games_into_subfolders_titled_after_game()
        {
            var fakeSeries = Builder<Platform>.CreateNew()
                .With(s => s.Title = "Sony PlayStation")
                .With(s => s.TitleSlug = "ps1")
                .With(s => s.Path = @"C:\Games\PlayStation".AsOsAgnostic())
                .With(s => s.RegionFolder = true)
                .With(s => s.SeriesType = SeriesTypes.Standard)
                .Build();

            _namingConfig.RenameEpisodes = true;
            _namingConfig.RegionFolderFormat = "USA";
            _namingConfig.StandardGameFormat = "{Game Title}";
            _namingConfig.DailyGameFormat = "{Game Title}/{Game Title}";

            var singleDiscEpisode = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(s => s.Title = "Castlevania - Symphony of the Night (USA)")
                .With(s => s.RegionNumber = 1)
                .With(s => s.GameNumber = 1)
                .Build().ToList();

            var singleDiscFile = Builder<RomFile>.CreateNew().Build();
            var singleDiscExpected = @"C:\Games\PlayStation\USA\Castlevania - Symphony of the Night (USA)\Castlevania - Symphony of the Night (USA).chd";
            Subject.BuildFilePath(singleDiscEpisode, fakeSeries, singleDiscFile, ".chd").Should().Be(singleDiscExpected.AsOsAgnostic());

            var multiDiscEpisode = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(s => s.Title = "Final Fantasy VII (USA) (Disc 1)")
                .With(s => s.RegionNumber = 1)
                .With(s => s.GameNumber = 1)
                .Build().ToList();

            var multiDiscFile = Builder<RomFile>.CreateNew().Build();
            var multiDiscExpected = @"C:\Games\PlayStation\USA\Final Fantasy VII (USA)\Final Fantasy VII (USA) (Disc 1).chd";
            Subject.BuildFilePath(multiDiscEpisode, fakeSeries, multiDiscFile, ".chd").Should().Be(multiDiscExpected.AsOsAgnostic());
        }
    }
}
