using System.Collections.Generic;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.GameImport.Specifications;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class MonitoredGameImportSpecificationFixture : CoreTest<MonitoredGameImportSpecification>
    {
        [Test]
        public void should_accept_existing_library_file_even_when_unmonitored()
        {
            var localGame = new LocalGame
            {
                Path = "/roms/psp/US/Game.iso",
                ExistingFile = true,
                Series = new Platform { Id = 1, Title = "Sony PlayStation Portable", Monitored = false },
                Episodes = new List<Game> { new Game { Id = 10, Title = "Game", Monitored = false } }
            };

            Subject.IsSatisfiedBy(localGame, new DownloadClientItem()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_manual_import_when_download_client_item_is_null()
        {
            var localGame = new LocalGame
            {
                Path = "/downloads/Game.iso",
                ExistingFile = false,
                Series = new Platform { Id = 1, Title = "Sony PlayStation Portable", Monitored = true },
                Episodes = new List<Game> { new Game { Id = 10, Title = "Game", Monitored = false } }
            };

            Subject.IsSatisfiedBy(localGame, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_new_download_when_platform_and_game_are_monitored()
        {
            var localGame = new LocalGame
            {
                Path = "/downloads/Game.iso",
                ExistingFile = false,
                Series = new Platform { Id = 1, Title = "Sony PlayStation Portable", Monitored = true },
                Episodes = new List<Game> { new Game { Id = 10, Title = "Game", Monitored = true } }
            };

            Subject.IsSatisfiedBy(localGame, new DownloadClientItem()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_new_download_when_game_is_unmonitored()
        {
            var localGame = new LocalGame
            {
                Path = "/downloads/Metal Gear Solid - Peace Walker (Japan) (v1.03).iso",
                ExistingFile = false,
                Series = new Platform { Id = 1, Title = "Sony PlayStation Portable", Monitored = true },
                Episodes = new List<Game> { new Game { Id = 10, Title = "Metal Gear Solid - Peace Walker", Monitored = false } }
            };

            var decision = Subject.IsSatisfiedBy(localGame, new DownloadClientItem());
            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.UnmonitoredDatMatch);
        }

        [Test]
        public void should_reject_new_download_when_platform_is_unmonitored()
        {
            var localGame = new LocalGame
            {
                Path = "/downloads/Game.iso",
                ExistingFile = false,
                Series = new Platform { Id = 1, Title = "Sony PlayStation Portable", Monitored = false },
                Episodes = new List<Game> { new Game { Id = 10, Title = "Game", Monitored = true } }
            };

            var decision = Subject.IsSatisfiedBy(localGame, new DownloadClientItem());
            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.UnmonitoredDatMatch);
        }
    }
}
