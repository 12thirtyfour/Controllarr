using System.Collections.Generic;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.History;
using Controllarr.Core.MediaFiles.GameImport.Specifications;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.EpisodeImport.Specifications
{
    [TestFixture]
    public class MatchesGrabSpecificationFixture : CoreTest<MatchesGrabSpecification>
    {
        private Game _episode1;
        private Game _episode2;
        private Game _episode3;
        private LocalGame _localEpisode;
        private DownloadClientItem _downloadClientItem;

        [SetUp]
        public void Setup()
        {
            _episode1 = Builder<Game>.CreateNew()
                .With(e => e.Id = 1)
                .Build();

            _episode2 = Builder<Game>.CreateNew()
                .With(e => e.Id = 2)
                .Build();

            _episode3 = Builder<Game>.CreateNew()
                .With(e => e.Id = 3)
                .Build();

            _localEpisode = Builder<LocalGame>.CreateNew()
                                                 .With(l => l.Path = @"C:\Test\Unsorted\Series.Title.S01E01.720p.HDTV-Controllarr\S01E05.mkv".AsOsAgnostic())
                                                 .With(l => l.Episodes = new List<Game> { _episode1 })
                                                 .With(l => l.Release = null)
                                                 .Build();

            _downloadClientItem = Builder<DownloadClientItem>.CreateNew().Build();
        }

        private void GivenHistoryForEpisodes(params Game[] episodes)
        {
            if (episodes.Empty())
            {
                return;
            }

            var grabbedHistories = Builder<GameHistory>.CreateListOfSize(episodes.Length)
                .All()
                .With(h => h.EventType == GameHistoryEventType.Grabbed)
                .BuildList();

            for (var i = 0; i < grabbedHistories.Count; i++)
            {
                grabbedHistories[i].GameId = episodes[i].Id;
            }

            _localEpisode.Release = new GrabbedReleaseInfo(grabbedHistories);
        }

        [Test]
        public void should_be_accepted_for_existing_file()
        {
            _localEpisode.ExistingFile = true;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_accepted_if_no_download_client_item()
        {
            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_accepted_if_no_grabbed_release_info()
        {
            GivenHistoryForEpisodes();

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_accepted_if_file_episode_matches_single_grabbed_release_info()
        {
            GivenHistoryForEpisodes(_episode1);

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_accepted_if_file_episode_is_in_multi_episode_grabbed_release_info()
        {
            GivenHistoryForEpisodes(_episode1, _episode2);

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_rejected_if_file_episode_does_not_match_single_grabbed_release_info()
        {
            GivenHistoryForEpisodes(_episode2);

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_be_rejected_if_file_episode_is_not_in_multi_episode_grabbed_release_info()
        {
            GivenHistoryForEpisodes(_episode2, _episode3);

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_be_accepted_if_release_type_is_season_pack()
        {
            GivenHistoryForEpisodes(_episode2);
            _localEpisode.Release.ReleaseType = ReleaseType.SeasonPack;

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_accepted_if_game_matches_by_title_on_same_series()
        {
            _episode1.Title = "Gran Turismo 6";
            _episode1.PlatformId = 10;
            _episode1.Monitored = true;

            _episode2.Title = "Gran Turismo 6";
            _episode2.PlatformId = 10;

            GivenHistoryForEpisodes(_episode2);
            Mocker.GetMock<IGameService>()
                .Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<Game> { _episode2 });

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_if_same_title_match_on_same_series_is_unmonitored()
        {
            _episode1.Title = "Metal Gear Solid - Peace Walker";
            _episode1.PlatformId = 10;
            _episode1.Monitored = false;

            _episode2.Title = "Metal Gear Solid - Peace Walker";
            _episode2.PlatformId = 10;
            _episode2.Monitored = true;

            GivenHistoryForEpisodes(_episode2);
            Mocker.GetMock<IGameService>()
                .Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<Game> { _episode2 });

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_with_game_title_in_message_not_episode()
        {
            _episode1.Title = "Gran Turismo 6";
            GivenHistoryForEpisodes(_episode2);

            var decision = Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem);
            decision.Accepted.Should().BeFalse();
            decision.Message.Should().Contain("Game 'Gran Turismo 6' was not found in the grabbed release");
        }

        [Test]
        public void should_be_accepted_if_verified_and_monitored_game_differs_from_grabbed_release()
        {
            _episode1.Monitored = true;
            _localEpisode.RomHashVerified = true;
            GivenHistoryForEpisodes(_episode2);

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_rejected_if_verified_game_differs_and_is_unmonitored()
        {
            _episode1.Monitored = false;
            _localEpisode.RomHashVerified = true;
            GivenHistoryForEpisodes(_episode2);

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_be_rejected_if_unverified_monitored_game_differs_from_grabbed_release()
        {
            _episode1.Monitored = true;
            _localEpisode.RomHashVerified = false;
            GivenHistoryForEpisodes(_episode2);

            Subject.IsSatisfiedBy(_localEpisode, _downloadClientItem).Accepted.Should().BeFalse();
        }
    }
}
