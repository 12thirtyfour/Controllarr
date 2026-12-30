using System.Linq;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.OrganizerTests.FileNameBuilderTests
{
    [TestFixture]
    public class PlatformYearFixture : CoreTest<FileNameBuilder>
    {
        private Platform _series;
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>
                    .CreateNew()
                    .Build();

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameEpisodes = true;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);

            Mocker.GetMock<IQualityDefinitionService>()
                .Setup(v => v.Get(Moq.It.IsAny<Quality>()))
                .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));
        }

        [TestCase("The Mist", 2017, "2017\\The Mist")]
        [TestCase("A", 2021, "2021\\A")]
        [TestCase("30 Rock", 2006, "2006\\30 Rock")]
        public void should_get_expected_folder_name_back(string title, int year, string expected)
        {
            _series.Title = title;
            _series.Year = year;
            _namingConfig.SeriesFolderFormat = "{Series Year}\\{Series Title}";

            Subject.GetSeriesFolder(_series).Should().Be(expected);
        }
    }
}
