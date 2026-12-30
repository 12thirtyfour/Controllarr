using System.Collections.Generic;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests.PlatformServiceTests
{
    [TestFixture]
    public class FindByTitleInexactFixture : CoreTest<PlatformService>
    {
        [Test]
        public void should_not_return_parent_platform_for_addon_release_title()
        {
            var jaguar = new Platform
            {
                Id = 1,
                Title = "Atari Jaguar",
                CleanTitle = "atarijaguar",
                TitleSlug = "jaguar"
            };

            Mocker.GetMock<ISeriesRepository>()
                .Setup(r => r.FindByTitleInexact(It.IsAny<string>()))
                .Returns(new List<Platform> { jaguar });

            var result = Subject.FindByTitleInexact("Atari Jaguar CD - Battlemorph (USA)");

            result.Should().BeNull();
        }

        [Test]
        public void should_return_matching_addon_platform_when_both_parent_and_addon_exist()
        {
            var jaguar = new Platform
            {
                Id = 1,
                Title = "Atari Jaguar",
                CleanTitle = "atarijaguar",
                TitleSlug = "jaguar"
            };

            var jaguarCd = new Platform
            {
                Id = 2,
                Title = "Atari Jaguar CD",
                CleanTitle = "atarijaguarcd",
                TitleSlug = "jaguarcd"
            };

            Mocker.GetMock<ISeriesRepository>()
                .Setup(r => r.FindByTitleInexact(It.IsAny<string>()))
                .Returns(new List<Platform> { jaguar, jaguarCd });

            var result = Subject.FindByTitleInexact("Atari Jaguar CD - Battlemorph (USA)");

            result.Should().NotBeNull();
            result.Id.Should().Be(2);
            result.TitleSlug.Should().Be("jaguarcd");
        }
    }
}
