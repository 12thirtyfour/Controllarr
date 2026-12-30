using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications.RssSync;
using Controllarr.Core.Download.Pending;
using Controllarr.Core.Languages;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests.RssSync
{
    [TestFixture]
    public class PendingSpecificationFixture : CoreTest<PendingSpecification>
    {
        private Platform _series;
        private Game _episode;
        private RemoteGame _remoteEpisode;

        private Platform _otherSeries;
        private Game _otherEpisode;

        private ReleaseInfo _releaseInfo;
        private ReleaseDecisionInformation _information = new(false, null);

        [SetUp]
        public void Setup()
        {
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

        private void GivenEmptyPendingQueue()
        {
            Mocker.GetMock<IPendingReleaseService>()
                .Setup(s => s.GetPendingQueue())
                .Returns(new List<Queue.Queue>());
        }

        private void GivenPendingQueue(IEnumerable<RemoteGame> remoteEpisodes)
        {
            var queue = remoteEpisodes.Select(remoteEpisode => new Queue.Queue
            {
                RemoteEpisode = remoteEpisode
            });

            Mocker.GetMock<IPendingReleaseService>()
                .Setup(s => s.GetPendingQueue())
                .Returns(queue.ToList());
        }

        [Test]
        public void should_return_true_when_pending_queue_is_empty()
        {
            GivenEmptyPendingQueue();

            Subject.IsSatisfiedBy(_remoteEpisode, _information).Accepted.Should().BeTrue();

            Mocker.GetMock<IPendingReleaseService>()
                .Verify(s => s.GetPendingQueue(), Times.Once);
        }

        [Test]
        public void should_return_true_when_not_pushed_release()
        {
            _remoteEpisode.ReleaseSource = ReleaseSourceType.Rss;

            GivenEmptyPendingQueue();

            Subject.IsSatisfiedBy(_remoteEpisode, _information).Accepted.Should().BeTrue();

            Mocker.GetMock<IPendingReleaseService>()
                .Verify(s => s.GetPendingQueue(), Times.Never);
        }

        [Test]
        public void should_return_true_when_series_and_episode_is_not_pending()
        {
            GivenEmptyPendingQueue();

            Mocker.GetMock<IPendingReleaseService>()
                .Setup(s => s.GetPendingQueue())
                .Returns(new List<Queue.Queue>
                {
                    new()
                    {
                        RemoteEpisode = new RemoteGame
                        {
                            Series = _otherSeries,
                            Episodes = new List<Game> { _otherEpisode }
                        }
                    }
                });

            Subject.IsSatisfiedBy(_remoteEpisode, _information).Accepted.Should().BeTrue();

            Mocker.GetMock<IPendingReleaseService>()
                .Verify(s => s.GetPendingQueue(), Times.Once);
        }

        [Test]
        public void should_return_true_when_episode_is_not_pending()
        {
            GivenEmptyPendingQueue();

            _otherEpisode.PlatformId = _series.Id;

            Mocker.GetMock<IPendingReleaseService>()
                .Setup(s => s.GetPendingQueue())
                .Returns(new List<Queue.Queue>
                {
                    new()
                    {
                        RemoteEpisode = new RemoteGame
                        {
                            Series = _series,
                            Episodes = new List<Game> { _otherEpisode }
                        }
                    }
                });

            Subject.IsSatisfiedBy(_remoteEpisode, _information).Accepted.Should().BeTrue();

            Mocker.GetMock<IPendingReleaseService>()
                .Verify(s => s.GetPendingQueue(), Times.Once);
        }

        [Test]
        public void should_return_false_when_episode_is_pending()
        {
            GivenEmptyPendingQueue();

            Mocker.GetMock<IPendingReleaseService>()
                .Setup(s => s.GetPendingQueue())
                .Returns(new List<Queue.Queue>
                {
                    new()
                    {
                        RemoteEpisode = new RemoteGame
                        {
                            Series = _series,
                            Episodes = new List<Game> { _episode }
                        }
                    }
                });

            Subject.IsSatisfiedBy(_remoteEpisode, _information).Accepted.Should().BeFalse();

            Mocker.GetMock<IPendingReleaseService>()
                .Verify(s => s.GetPendingQueue(), Times.Once);
        }
    }
}
