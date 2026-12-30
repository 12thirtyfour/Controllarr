using System.Collections.Generic;
using System.IO;
using Controllarr.Core.Games;
using Controllarr.Core.Organizer;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.OrganizerTests
{
    [TestFixture]
    public class GetPlatformFolderFixture : CoreTest<FileNameBuilder>
    {
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _namingConfig = NamingConfig.Default;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);

            Mocker.GetMock<IPlatformCatalogService>()
                  .Setup(c => c.GetAll()).Returns(new List<PlatformDefinition>());
        }

        [TestCase("30 Rock", "{Series Title}", "30 Rock")]
        [TestCase("30 Rock", "{Series.Title}", "30.Rock")]
        [TestCase("24/7 Road to the NHL Winter Classic", "{Series Title}", "24+7 Road to the NHL Winter Classic")]
        [TestCase("Venture Bros.", "{Series.Title}", "Venture.Bros")]
        [TestCase(".hack", "{Series.Title}", "hack")]
        [TestCase("30 Rock", ".{Series.Title}.", "30.Rock")]
        public void should_use_seriesFolderFormat_to_build_folder_name(string seriesTitle, string format, string expected)
        {
            _namingConfig.SeriesFolderFormat = format;

            var series = new Platform { Title = seriesTitle };

            Subject.GetSeriesFolder(series).Should().Be(expected);
        }

        [Test]
        public void should_use_manufacturer_and_platform_as_default_series_folder()
        {
            Mocker.GetMock<IPlatformCatalogService>()
                  .Setup(c => c.GetAll())
                  .Returns(new PlatformCatalogService().GetAll());

            var namingConfig = NamingConfig.Default;
            namingConfig.SeriesFolderFormat = "{Manufacturer}/{Platform}";

            var snes = new Platform
            {
                Title = "Super Nintendo Entertainment System",
                TitleSlug = "snes"
            };

            var genesis = new Platform
            {
                Title = "Sega Genesis",
                TitleSlug = "genesis"
            };

            Subject.GetSeriesFolder(snes, namingConfig).Should().Be("Nintendo/Super Nintendo");
            Subject.GetSeriesFolder(genesis, namingConfig).Should().Be("Sega/Genesis");
        }

        [Test]
        public void should_build_platform_region_path_with_regional_console_names()
        {
            Mocker.GetMock<IPlatformCatalogService>()
                  .Setup(c => c.GetAll())
                  .Returns(new PlatformCatalogService().GetAll());

            Mocker.GetMock<Controllarr.Core.Qualities.IQualityDefinitionService>()
                  .Setup(c => c.Get(Moq.It.IsAny<Controllarr.Core.Qualities.Quality>()))
                  .Returns(new Controllarr.Core.Qualities.QualityDefinition { Title = "Verified" });

            var root = Path.Combine("Library", "ROMs");

            Subject.BuildPlatformRegionPath(root, "snes", "US")
                   .Should().Be(Path.Combine(root, "Nintendo", "Super Nintendo", "US"));

            Subject.BuildPlatformRegionPath(root, "snes", "JP")
                   .Should().Be(Path.Combine(root, "Nintendo", "Super Famicom", "JP"));

            Subject.BuildPlatformRegionPath(root, "genesis", "EU")
                   .Should().Be(Path.Combine(root, "Sega", "Mega Drive", "EU"));
        }

        [Test]
        public void should_build_rom_file_names_for_nointro_and_htgdb_presets()
        {
            Mocker.GetMock<IPlatformCatalogService>()
                  .Setup(c => c.GetAll())
                  .Returns(new PlatformCatalogService().GetAll());

            Mocker.GetMock<Controllarr.Core.Qualities.IQualityDefinitionService>()
                  .Setup(c => c.Get(Moq.It.IsAny<Controllarr.Core.Qualities.Quality>()))
                  .Returns(new Controllarr.Core.Qualities.QualityDefinition { Title = "Verified" });

            var romInfo = RomParser.ParseRomName("Chrono Trigger (USA) (Rev A).sfc");

            Subject.BuildRomFileName(romInfo, "snes", RomNamingPreset.NoIntroStandard)
                   .Should().Be("Chrono Trigger (USA) (Rev A).sfc");

            Subject.BuildRomFileName(romInfo, "snes", RomNamingPreset.SmokeMonsterHtgdb)
                   .Should().Be("USA/A-F/Chrono Trigger (USA) (Rev A).sfc");

            Subject.BuildRomFileName(romInfo, "snes", RomNamingPreset.FlatConsole)
                   .Should().Be("Nintendo/Super Nintendo/Chrono Trigger (USA).sfc");
        }

        [Test]
        public void should_resolve_unified_console_region_and_game_naming_tokens()
        {
            Mocker.GetMock<IPlatformCatalogService>()
                  .Setup(c => c.GetAll())
                  .Returns(new PlatformCatalogService().GetAll());

            Mocker.GetMock<Controllarr.Core.Qualities.IQualityDefinitionService>()
                  .Setup(c => c.Get(Moq.It.IsAny<Controllarr.Core.Qualities.Quality>()))
                  .Returns(new Controllarr.Core.Qualities.QualityDefinition { Title = "Verified" });

            _namingConfig.RenameEpisodes = true;
            _namingConfig.SeriesFolderFormat = "{Platform Short}";
            _namingConfig.RegionFolderFormat = "{Region Code}";
            _namingConfig.StandardGameFormat = "{Game CleanTitle} ({Release Year}) ({Version}) ({Disc})";
            _namingConfig.DailyGameFormat = "{Game CleanTitle} ({Release Year}) ({Version}) ({Disc})";

            var series = new Platform
            {
                Title = "PlayStation",
                TitleSlug = "psx",
                Year = 1995,
                Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 1, Title = "USA" }
                }
            };

            var episode = new Game
            {
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Final Fantasy VII (USA) (Rev 1) (Disc 1)",
                ReleaseDate = "1997-09-07"
            };

            var episodeFile = new Controllarr.Core.MediaFiles.RomFile
            {
                Quality = new Controllarr.Core.Qualities.QualityModel(Controllarr.Core.Qualities.Quality.Unknown),
                SceneName = "Final Fantasy VII (USA) (Rev 1) (Disc 1)"
            };

            Subject.GetSeriesFolder(series, _namingConfig).Should().Be("PS1");
            Subject.GetRegionFolder(series, 1, _namingConfig).Should().Be("US");
            Subject.BuildFileName(new List<Game> { episode }, series, episodeFile, ".chd", _namingConfig)
                   .Should().Be("Final Fantasy VII USA Rev 1 Disc 1 (1997) (Rev 1) (Disc 1).chd");
        }

        [Test]
        public void should_resolve_tosec_and_smokemonster_database_naming_tokens()
        {
            Mocker.GetMock<IPlatformCatalogService>()
                  .Setup(c => c.GetAll())
                  .Returns(new PlatformCatalogService().GetAll());

            Mocker.GetMock<Controllarr.Core.Qualities.IQualityDefinitionService>()
                  .Setup(c => c.Get(Moq.It.IsAny<Controllarr.Core.Qualities.Quality>()))
                  .Returns(new Controllarr.Core.Qualities.QualityDefinition { Title = "Verified" });

            _namingConfig.RenameEpisodes = true;
            _namingConfig.SeriesFolderFormat = "{Publisher} {Platform}";
            _namingConfig.RegionFolderFormat = "{Region}";
            _namingConfig.StandardGameFormat = "{Game FirstLetter} - {Game Title} ({Release Year}) ({Language}) {Dump Tags}";
            _namingConfig.DailyGameFormat = "{Game FirstLetter} - {Game Title} ({Release Year}) ({Language}) {Dump Tags}";

            var series = new Platform
            {
                Title = "Super Nintendo Entertainment System",
                TitleSlug = "snes",
                Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 1, Title = "USA" }
                }
            };

            var episode = new Game
            {
                Title = "Chrono Trigger",
                ReleaseDate = "1995-03-11",
                RegionNumber = 1
            };

            var episodeFile = new Controllarr.Core.MediaFiles.RomFile
            {
                Quality = new Controllarr.Core.Qualities.QualityModel(Controllarr.Core.Qualities.Quality.Unknown),
                SceneName = "Chrono Trigger (USA) [!]"
            };

            Subject.GetSeriesFolder(series, _namingConfig).Should().Be("Nintendo Super Nintendo");
            Subject.BuildFileName(new List<Game> { episode }, series, episodeFile, ".sfc", _namingConfig)
                   .Should().Be("C - Chrono Trigger (1995) (en) [!].sfc");
        }
    }
}
