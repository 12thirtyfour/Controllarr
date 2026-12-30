using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.MediaFiles;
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
    public class ReplaceCharacterFixture : CoreTest<FileNameBuilder>
    {
        private Platform _series;
        private Game _episode;
        private RomFile _episodeFile;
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

            _episodeFile = new RomFile { Quality = new QualityModel(Quality.UnverifiedRaw), ReleaseGroup = "SonarrTest" };

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameEpisodes = true;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);

            Mocker.GetMock<IQualityDefinitionService>()
                .Setup(v => v.Get(Moq.It.IsAny<Quality>()))
                .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));
        }

// { "\\", "/", "<", ">", "?", "*", ":", "|", "\"" };
//        { "+", "+", "", "", "!", "-", " -", "", "" };

        [TestCase("CSI: Crime Scene Investigation", "CSI - Crime Scene Investigation")]
        [TestCase("Code:Breaker", "Code-Breaker")]
        [TestCase("Back Slash\\", "Back Slash+")]
        [TestCase("Forward Slash/", "Forward Slash+")]
        [TestCase("Greater Than>", "Greater Than")]
        [TestCase("Less Than<", "Less Than")]
        [TestCase("Question Mark?", "Question Mark!")]
        [TestCase("Aster*sk", "Aster-sk")]
        [TestCase("Colon: Two Periods", "Colon - Two Periods")]
        [TestCase("Pipe|", "Pipe")]
        [TestCase("Quotes\"", "Quotes")]
        public void should_replace_illegal_characters(string title, string expected)
        {
            _series.Title = title;
            _namingConfig.StandardGameFormat = "{Series Title}";

            Subject.BuildFileName(new List<Game> { _episode }, _series, _episodeFile)
                   .Should().Be(expected);
        }
    }
}
