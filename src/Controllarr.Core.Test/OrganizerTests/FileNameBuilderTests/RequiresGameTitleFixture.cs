using System.Collections.Generic;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.OrganizerTests.FileNameBuilderTests
{
    [TestFixture]
    public class RequiresGameTitleFixture : CoreTest<FileNameBuilder>
    {
        private Platform _series;
        private Game _episode;
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>
                    .CreateNew()
                    .With(s => s.Title = "South Park")
                    .Build();

            _episode = Builder<Game>.CreateNew()
                            .With(e => e.Title = "City Sushi")
                            .With(e => e.RegionNumber = 15)
                            .With(e => e.GameNumber = 6)
                            .With(e => e.AbsoluteGameNumber = 100)
                            .Build();

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameEpisodes = true;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);
        }

        [Test]
        public void should_return_false_when_episode_title_is_not_part_of_the_pattern()
        {
            _namingConfig.StandardGameFormat = "{Series Title} S{season:00}E{episode:00}";
            Subject.RequiresEpisodeTitle(_series, new List<Game> { _episode }).Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_renaming_episodes_is_off()
        {
            _namingConfig.RenameEpisodes = false;
            Subject.RequiresEpisodeTitle(_series, new List<Game> { _episode }).Should().BeFalse();
        }

        [Test]
        public void should_return_true_when_episode_title_is_part_of_the_pattern()
        {
            Subject.RequiresEpisodeTitle(_series, new List<Game> { _episode }).Should().BeTrue();
        }
    }
}
