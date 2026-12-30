using System;
using System.Collections.Generic;
using System.IO;
using Controllarr.Common.Disk;
using Controllarr.Core.Configuration;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications.RssSync;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests.RssSync
{
    [TestFixture]
    public class DeletedRomFileSpecificationFixture : CoreTest<DeletedRomFileSpecification>
    {
        private RemoteGame _parseResultMulti;
        private RemoteGame _parseResultSingle;
        private RomFile _firstFile;
        private RomFile _secondFile;

        [SetUp]
        public void Setup()
        {
            _firstFile = new RomFile
            {
                Id = 1,
                RelativePath = "My.Series.S01E01.mkv",
                Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)),
                DateAdded = DateTime.Now
            };
            _secondFile = new RomFile
            {
                Id = 2,
                RelativePath = "My.Series.S01E02.mkv",
                Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)),
                DateAdded = DateTime.Now
            };

            var singleEpisodeList = new List<Game> { new Game { RomFile = _firstFile, RomFileId = 1 } };
            var doubleEpisodeList = new List<Game>
            {
                new Game { RomFile = _firstFile, RomFileId = 1 },
                new Game { RomFile = _secondFile, RomFileId = 2 }
            };

            var fakeSeries = Builder<Platform>.CreateNew()
                         .With(c => c.QualityProfile = new QualityProfile { Cutoff = Quality.NoIntroVerified.Id })
                         .With(c => c.Path = @"C:\Series\My.Series".AsOsAgnostic())
                         .Build();

            _parseResultMulti = new RemoteGame
            {
                Series = fakeSeries,
                ParsedEpisodeInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.TranslationPatch, new Revision(version: 2)) },
                Episodes = doubleEpisodeList
            };

            _parseResultSingle = new RemoteGame
            {
                Series = fakeSeries,
                ParsedEpisodeInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.TranslationPatch, new Revision(version: 2)) },
                Episodes = singleEpisodeList
            };

            GivenUnmonitorDeletedEpisodes(true);
        }

        private void GivenUnmonitorDeletedEpisodes(bool enabled)
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(v => v.AutoUnmonitorPreviouslyDownloadedGames)
                  .Returns(enabled);
        }

        private void WithExistingFile(RomFile episodeFile)
        {
            var path = Path.Combine(@"C:\Series\My.Series".AsOsAgnostic(), episodeFile.RelativePath);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(v => v.FileExists(path))
                  .Returns(true);
        }

        [Test]
        public void should_return_true_when_unmonitor_deleted_episdes_is_off()
        {
            GivenUnmonitorDeletedEpisodes(false);

            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_when_searching()
        {
            Subject.IsSatisfiedBy(_parseResultSingle, new ReleaseDecisionInformation(false, new SeasonSearchCriteria())).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_file_exists()
        {
            WithExistingFile(_firstFile);

            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_file_is_missing()
        {
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_both_of_multiple_episode_exist()
        {
            WithExistingFile(_firstFile);
            WithExistingFile(_secondFile);

            Subject.IsSatisfiedBy(_parseResultMulti, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_one_of_multiple_episode_is_missing()
        {
            WithExistingFile(_firstFile);

            Subject.IsSatisfiedBy(_parseResultMulti, new()).Accepted.Should().BeFalse();
        }
    }
}
