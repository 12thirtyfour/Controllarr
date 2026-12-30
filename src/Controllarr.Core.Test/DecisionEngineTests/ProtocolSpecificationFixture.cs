using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Indexers;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class ProtocolSpecificationFixture : CoreTest<ProtocolSpecification>
    {
        private RemoteGame _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            _remoteEpisode = new RemoteGame
            {
                Release = new ReleaseInfo(),
                Series = new Platform()
            };
        }

        private void GivenProtocol(DownloadProtocol downloadProtocol)
        {
            _remoteEpisode.Release.DownloadProtocol = downloadProtocol;
        }

        [Test]
        public void should_be_true_if_usenet()
        {
            GivenProtocol(DownloadProtocol.Usenet);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_true_if_torrent()
        {
            GivenProtocol(DownloadProtocol.Torrent);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_true_if_http()
        {
            GivenProtocol(DownloadProtocol.Http);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_be_false_if_protocol_is_unknown()
        {
            GivenProtocol(DownloadProtocol.Unknown);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }
    }
}
