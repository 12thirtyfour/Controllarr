using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.GameImport.Specifications;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class HiddenRegionSpecificationFixture : CoreTest<HiddenRegionSpecification>
    {
        [Test]
        public void should_accept_when_no_regions_are_hidden()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns(string.Empty);

            var localGame = new LocalGame
            {
                Path = "/roms/snes/US/Super Mario World (USA).sfc",
                Episodes = new List<Game> { new Game { RegionNumber = GameCatalogProxy.RegionUsa } }
            };

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_when_matched_game_belongs_to_hidden_region()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns("6,8");

            var localGame = new LocalGame
            {
                Path = "/roms/snes/ROM Hacks/Kaizo Mario World.sfc",
                Episodes = new List<Game> { new Game { RegionNumber = GameCatalogProxy.RegionRomHacks } }
            };

            var decision = Subject.IsSatisfiedBy(localGame, null);
            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.HiddenRegion);
        }

        [Test]
        public void should_reject_bios_file_when_bios_region_is_hidden()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns("-1");

            var localGame = new LocalGame
            {
                Path = "/roms/ps1/BIOS/scph5501.bin",
                FileEpisodeInfo = new ParsedGameInfo { ReleaseTitle = "[BIOS] PlayStation (USA)" }
            };

            var decision = Subject.IsSatisfiedBy(localGame, null);
            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.HiddenRegion);
        }

        [Test]
        public void should_accept_visible_region_when_other_regions_are_hidden()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns("-1,6,8");

            var localGame = new LocalGame
            {
                Path = "/roms/snes/US/Chrono Trigger (USA).sfc",
                Episodes = new List<Game> { new Game { RegionNumber = GameCatalogProxy.RegionUsa } }
            };

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeTrue();
        }
    }
}
