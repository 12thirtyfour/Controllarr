using System.Collections.Generic;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.OrganizerTests
{
    [TestFixture]
    public class GetRegionFolderFixture : CoreTest<FileNameBuilder>
    {
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _namingConfig = NamingConfig.Default;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);
        }

        [TestCase("Venture Bros.", 1, "{Series.Title}.{season:00}", "Venture.Bros.01")]
        [TestCase("Venture Bros.", 1, "{Series Title} Season {season:00}", "Venture Bros. Season 01")]
        [TestCase("Series Title?", 1, "{Series Title} Season {season:00}", "Series Title! Season 01")]
        [TestCase("Series Title?", 1, "Season {season:00} - {Season Title}", "Season 01 - Part 1!")]
        [TestCase("Series Title?", 1, "Season {season:00} - {Season CleanTitle}", "Season 01 - Part 1")]
        public void should_use_seriesFolderFormat_to_build_folder_name(string seriesTitle, int regionNumber, string format, string expected)
        {
            _namingConfig.RegionFolderFormat = format;

            var series = new Platform
            {
                Title = seriesTitle, Seasons = new List<Region>
                {
                    new Region
                    {
                        RegionNumber = regionNumber,
                        Title = $"Part {regionNumber}?"
                    }
                }
            };

            Subject.GetRegionFolder(series, regionNumber, _namingConfig).Should().Be(expected);
        }

        [Test]
        public void should_conditionally_add_title()
        {
            _namingConfig.RegionFolderFormat = "Season {season:00}{ - SeasonTitle}";

            var regionNumber = 1;

            var series = new Platform
            {
                Title = "Series Title",
                Seasons = new List<Region>
                {
                    new Region
                    {
                        RegionNumber = regionNumber,
                        Title = null
                    }
                }
            };

            Subject.GetRegionFolder(series, regionNumber, _namingConfig).Should().Be("Season 01");
        }

        [TestCase("Season {season:00} - {Season Title}")]
        [TestCase("Season {season:00} - {Season CleanTitle}")]
        public void should_not_throw_when_season_has_no_title(string format)
        {
            _namingConfig.RegionFolderFormat = format;

            var regionNumber = 1;

            var series = new Platform
            {
                Title = "Series Title",
                Seasons = new List<Region>
                {
                    new Region
                    {
                        RegionNumber = regionNumber,
                        Title = null
                    }
                }
            };

            Subject.GetRegionFolder(series, regionNumber, _namingConfig).Should().Be("Season 01");
        }

        [Test]
        public void should_truncate_from_beginning()
        {
            _namingConfig.RegionFolderFormat = "Season {season:00}{ - SeasonTitle:10}";

            var regionNumber = 1;

            var series = new Platform
            {
                Title = "Series Title",
                Seasons = new List<Region>
                {
                    new Region
                    {
                        RegionNumber = regionNumber,
                        Title = "Partial Title"
                    }
                }
            };

            Subject.GetRegionFolder(series, regionNumber, _namingConfig).Should().Be("Season 01 - Partial...");
        }

        [Test]
        public void should_truncate_from_from_end()
        {
            _namingConfig.RegionFolderFormat = "Season {season:00}{ - SeasonTitle:-8}";

            var regionNumber = 1;

            var series = new Platform
            {
                Title = "Series Title",
                Seasons = new List<Region>
                {
                    new Region
                    {
                        RegionNumber = regionNumber,
                        Title = "Partial Title"
                    }
                }
            };

            Subject.GetRegionFolder(series, regionNumber, _namingConfig).Should().Be("Season 01 - ...Title");
        }
    }
}
