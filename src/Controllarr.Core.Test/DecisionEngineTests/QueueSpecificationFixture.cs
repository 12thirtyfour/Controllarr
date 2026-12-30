using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Configuration;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Languages;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Queue;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class QueueSpecificationFixture : CoreTest<QueueSpecification>
    {
        private Platform _series;
        private Game _episode;
        private RemoteGame _remoteEpisode;

        private Platform _otherSeries;
        private Game _otherEpisode;

        private ReleaseInfo _releaseInfo;

        [SetUp]
        public void Setup()
        {
            Mocker.Resolve<UpgradableSpecification>();

            _series = Builder<Platform>.CreateNew()
                                     .With(e => e.QualityProfile = new QualityProfile
                                                                {
                                                                    UpgradeAllowed = true,
                                                                    Items = Qualities.QualityFixture.GetDefaultQualities()
                                                                })
                                     .Build();

            _episode = Builder<Game>.CreateNew()
                                       .With(e => e.PlatformId = _series.Id)
                                       .Build();

            _otherSeries = Builder<Platform>.CreateNew()
                                          .With(s => s.Id = 2)
                                          .Build();

            _otherEpisode = Builder<Game>.CreateNew()
                                            .With(e => e.PlatformId = _otherSeries.Id)
                                            .With(e => e.Id = 2)
                                            .With(e => e.RegionNumber = 2)
                                            .With(e => e.GameNumber = 2)
                                            .Build();

            _releaseInfo = Builder<ReleaseInfo>.CreateNew()
                                               .Build();

            _remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                   .With(r => r.Series = _series)
                                                   .With(r => r.Episodes = new List<Game> { _episode })
                                                   .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.TranslationPatch), Languages = new List<Language> { Language.Spanish } })
                                                   .Build();
        }

        private void GivenEmptyQueue()
        {
            Mocker.GetMock<IQueueService>()
                .Setup(s => s.GetQueue())
                .Returns(new List<Queue.Queue>());
        }

        private void GivenQueue(IEnumerable<RemoteGame> remoteEpisodes, TrackedDownloadState trackedDownloadState = TrackedDownloadState.Downloading)
        {
            var queue = remoteEpisodes.Select(remoteEpisode => new Queue.Queue
            {
                RemoteEpisode = remoteEpisode,
                TrackedDownloadState = trackedDownloadState
            });

            Mocker.GetMock<IQueueService>()
                .Setup(s => s.GetQueue())
                .Returns(queue.ToList());
        }

        [Test]
        public void should_return_true_when_queue_is_empty()
        {
            GivenEmptyQueue();
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_when_series_doesnt_match()
        {
            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _otherSeries)
                                                      .With(r => r.Episodes = new List<Game> { _episode })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_everything_is_the_same()
        {
            _series.QualityProfile.Value.Cutoff = Quality.NoIntroVerified.Id;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _episode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.TranslationPatch),
                    Languages = new List<Language> { Language.Spanish }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_when_quality_in_queue_is_lower()
        {
            _series.QualityProfile.Value.Cutoff = Quality.NoIntroVerified.Id;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                                                       {
                                                                                           Quality = new QualityModel(Quality.BetaProto),
                                                                                           Languages = new List<Language> { Language.Spanish }
                                                                                       })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_when_quality_in_queue_is_lower_but_language_is_higher()
        {
            _series.QualityProfile.Value.Cutoff = Quality.NoIntroVerified.Id;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                      {
                                                          Quality = new QualityModel(Quality.BetaProto),
                                                          Languages = new List<Language> { Language.English }
                                                      })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_when_episode_doesnt_match()
        {
            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _otherEpisode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                                                       {
                                                                                           Quality = new QualityModel(Quality.TranslationPatch)
                                                                                       })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_when_qualities_are_the_same_and_languages_are_the_same()
        {
            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                                                       {
                                                                                           Quality = new QualityModel(Quality.TranslationPatch),
                                                                                           Languages = new List<Language> { Language.Spanish },
                                                                                       })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_when_quality_in_queue_is_better()
        {
            _series.QualityProfile.Value.Cutoff = Quality.NoIntroVerified.Id;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                                                       {
                                                                                           Quality = new QualityModel(Quality.UnverifiedRaw),
                                                                                           Languages = new List<Language> { Language.English }
                                                                                       })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_matching_multi_episode_is_in_queue()
        {
            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode, _otherEpisode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                      {
                                                          Quality = new QualityModel(Quality.UnverifiedRaw),
                                                          Languages = new List<Language> { Language.English }
                                                      })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_multi_episode_has_one_episode_in_queue()
        {
            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                      {
                                                          Quality = new QualityModel(Quality.UnverifiedRaw),
                                                          Languages = new List<Language> { Language.English }
                                                      })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            _remoteEpisode.Episodes.Add(_otherEpisode);

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_multi_part_episode_is_already_in_queue()
        {
            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode, _otherEpisode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                      {
                                                          Quality = new QualityModel(Quality.UnverifiedRaw),
                                                          Languages = new List<Language> { Language.English }
                                                      })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            _remoteEpisode.Episodes.Add(_otherEpisode);

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_multi_part_episode_has_two_episodes_in_queue()
        {
            var remoteEpisodes = Builder<RemoteGame>.CreateListOfSize(2)
                                                       .All()
                                                       .With(r => r.Series = _series)
                                                       .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                                                        {
                                                                                            Quality =
                                                                                                new QualityModel(
                                                                                                Quality.UnverifiedRaw),
                                                                                            Languages = new List<Language> { Language.English }
                                                                                        })
                                                       .With(r => r.Release = _releaseInfo)
                                                       .TheFirst(1)
                                                       .With(r => r.Episodes = new List<Game> { _episode })
                                                       .TheNext(1)
                                                       .With(r => r.Episodes = new List<Game> { _otherEpisode })
                                                       .Build();

            _remoteEpisode.Episodes.Add(_otherEpisode);
            GivenQueue(remoteEpisodes);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_quality_in_queue_meets_cutoff()
        {
            _series.QualityProfile.Value.Cutoff = _remoteEpisode.ParsedEpisodeInfo.Quality.Quality.Id;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                                                      .With(r => r.Series = _series)
                                                      .With(r => r.Episodes = new List<Game> { _episode })
                                                      .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                                                      {
                                                          Quality = new QualityModel(Quality.UnverifiedRaw),
                                                          Languages = new List<Language> { Language.Spanish }
                                                      })
                                                      .With(r => r.Release = _releaseInfo)
                                                      .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_when_quality_are_the_same_language_is_better_and_upgrade_allowed_is_false_for_language_profile()
        {
            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _episode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.TranslationPatch),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_when_quality_is_better_languages_are_the_same_and_upgrade_allowed_is_false_for_quality_profile()
        {
            _series.QualityProfile.Value.Cutoff = Quality.NoIntroVerified.Id;
            _series.QualityProfile.Value.UpgradeAllowed = false;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _episode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.NoIntroVerified),
                    Languages = new List<Language> { Language.Spanish }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_everything_is_the_same_for_failed_pending()
        {
            _series.QualityProfile.Value.Cutoff = Quality.NoIntroVerified.Id;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _episode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.TranslationPatch),
                    Languages = new List<Language> { Language.Spanish }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode }, TrackedDownloadState.FailedPending);

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_same_quality_non_proper_in_queue()
        {
            _remoteEpisode.ParsedEpisodeInfo.Quality = new QualityModel(Quality.UnverifiedRaw, new Revision(2));
            _series.QualityProfile.Value.Cutoff = _remoteEpisode.ParsedEpisodeInfo.Quality.Quality.Id;

            var remoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _episode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.UnverifiedRaw),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            GivenQueue(new List<RemoteGame> { remoteEpisode });

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_if_full_collection_for_same_platform_is_in_queue()
        {
            var otherGame = new Game { Id = 999, RegionNumber = 1, GameNumber = 99 };
            var queuedCollection = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { otherGame })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    FullSeason = true,
                    Quality = new QualityModel(Quality.VerifiedGoodDump),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            GivenQueue(new List<RemoteGame> { queuedCollection });

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_accept_if_full_collection_for_same_platform_in_queue_is_failed_pending()
        {
            var otherGame = new Game { Id = 999, RegionNumber = 1, GameNumber = 99 };
            var queuedCollection = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { otherGame })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    FullSeason = true,
                    Quality = new QualityModel(Quality.VerifiedGoodDump),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            GivenQueue(new List<RemoteGame> { queuedCollection }, TrackedDownloadState.FailedPending);

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_second_grab_when_http_download_is_already_in_queue_even_with_unknown_quality()
        {
            var queuedRemoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _episode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.Unknown),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = _releaseInfo)
                .Build();

            _remoteEpisode.ParsedEpisodeInfo.Quality = new QualityModel(Quality.NoIntroVerified);

            Mocker.GetMock<Controllarr.Core.Queue.IQueueService>()
                  .Setup(s => s.GetQueue())
                  .Returns(new List<Controllarr.Core.Queue.Queue>
                  {
                      new Controllarr.Core.Queue.Queue
                      {
                          Title = "Queued IA Game",
                          RemoteEpisode = queuedRemoteEpisode,
                          TrackedDownloadState = TrackedDownloadState.Downloading,
                          Protocol = Controllarr.Core.Indexers.DownloadProtocol.Http
                      }
                  });

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_duplicate_release_url_or_guid_in_queue_for_different_game_row_on_same_platform()
        {
            var queuedRelease = Builder<ReleaseInfo>.CreateNew()
                .With(r => r.Guid = "IA-arcade_stinger")
                .With(r => r.DownloadUrl = "https://archive.org/compress/arcade_stinger")
                .Build();

            var queuedRemoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _otherEpisode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.Unknown),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = queuedRelease)
                .Build();

            GivenQueue(new List<RemoteGame> { queuedRemoteEpisode });

            _remoteEpisode.Release = Builder<ReleaseInfo>.CreateNew()
                .With(r => r.Guid = "IA-arcade_stinger")
                .With(r => r.DownloadUrl = "https://archive.org/compress/arcade_stinger")
                .Build();

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_duplicate_release_title_from_different_indexer_in_queue()
        {
            var queuedRelease = Builder<ReleaseInfo>.CreateNew()
                .With(r => r.Title = "Fallout 3 - Game of the Year Edition (USA) (DLC)")
                .With(r => r.Guid = "indexer-a-guid-1")
                .With(r => r.DownloadUrl = "https://indexer-a.example/1")
                .Build();

            var queuedRemoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _otherEpisode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.Unknown),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = queuedRelease)
                .Build();

            GivenQueue(new List<RemoteGame> { queuedRemoteEpisode });

            _remoteEpisode.Release = Builder<ReleaseInfo>.CreateNew()
                .With(r => r.Title = "Fallout 3 - Game of the Year Edition (USA) (DLC)")
                .With(r => r.Guid = "indexer-b-guid-99")
                .With(r => r.DownloadUrl = "https://indexer-b.example/99")
                .Build();

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_duplicate_torrent_infohash_in_queue()
        {
            var queuedRelease = Builder<TorrentInfo>.CreateNew()
                .With(r => r.Title = "Fallout 3 GOTY [Indexer A]")
                .With(r => r.InfoHash = "AABBCCDDEEFF00112233445566778899AABBCCDD")
                .With(r => r.Guid = "torrent-a")
                .With(r => r.DownloadUrl = "https://tracker-a.example/1.torrent")
                .Build();

            var queuedRemoteEpisode = Builder<RemoteGame>.CreateNew()
                .With(r => r.Series = _series)
                .With(r => r.Episodes = new List<Game> { _otherEpisode })
                .With(r => r.ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.Unknown),
                    Languages = new List<Language> { Language.English }
                })
                .With(r => r.Release = queuedRelease)
                .Build();

            GivenQueue(new List<RemoteGame> { queuedRemoteEpisode });

            _remoteEpisode.Release = Builder<TorrentInfo>.CreateNew()
                .With(r => r.Title = "Fallout.3.GOTY.Complete-GROUP")
                .With(r => r.InfoHash = "aabbccddeeff00112233445566778899aabbccdd")
                .With(r => r.Guid = "torrent-b")
                .With(r => r.DownloadUrl = "https://tracker-b.example/2.torrent")
                .Build();

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }
    }
}
