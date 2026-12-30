using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class AcceptableSizeSpecificationFixture : CoreTest<AcceptableSizeSpecification>
    {
        private RemoteGame _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            _remoteEpisode = new RemoteGame
            {
                Series = new Platform(),
                ParsedEpisodeInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.VerifiedGoodDump) },
                Release = new ReleaseInfo { Size = 100 * 1024 * 1024 }
            };
        }

        [Test]
        public void should_accept_rom_release_candidate_without_runtime_restriction()
        {
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }
    }
}
