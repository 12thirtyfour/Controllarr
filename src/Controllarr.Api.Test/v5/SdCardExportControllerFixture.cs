using System.Collections.Generic;
using System.Linq;
using Controllarr.Api.V5.Games;
using Controllarr.Core.Bios;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Export;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NUnit.Framework;

namespace Controllarr.Api.Test.v5
{
    [TestFixture]
    public class SdCardExportControllerFixture
    {
        private Mock<ISdCardExporterService> _exporterMock;
        private Mock<IPlatformService> _platformServiceMock;
        private Mock<IMediaFileService> _mediaFileServiceMock;
        private Mock<IGameService> _gameServiceMock;
        private Mock<IBiosService> _biosServiceMock;
        private SdCardExportController _subject;

        [SetUp]
        public void Setup()
        {
            _exporterMock = new Mock<ISdCardExporterService>();
            _platformServiceMock = new Mock<IPlatformService>();
            _mediaFileServiceMock = new Mock<IMediaFileService>();
            _gameServiceMock = new Mock<IGameService>();
            _biosServiceMock = new Mock<IBiosService>();

            _exporterMock
                .Setup(e => e.IsPlatformSupportedByProfile(It.IsAny<SdCardDeviceProfile>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(true);

            _exporterMock
                .Setup(e => e.ExportToSdCard(
                    It.IsAny<SdCardDeviceProfile>(),
                    It.IsAny<string>(),
                    It.IsAny<IEnumerable<SdCardExportItem>>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>()))
                .Returns(new SdCardExportResult { ExportedCount = 1 });

            _subject = new SdCardExportController(
                _exporterMock.Object,
                _platformServiceMock.Object,
                _mediaFileServiceMock.Object,
                _gameServiceMock.Object,
                _biosServiceMock.Object);
        }

        [Test]
        public void ExportFromLibrary_should_use_full_bios_path_for_source_file_path()
        {
            var platform = new Platform
            {
                Id = 1,
                Title = "PlayStation",
                TitleSlug = "ps1",
                Path = "/roms/ps1",
                Monitored = true
            };

            _platformServiceMock.Setup(s => s.GetSeries(1)).Returns(platform);
            _mediaFileServiceMock.Setup(m => m.GetFilesBySeries(1)).Returns(new List<RomFile>());
            _gameServiceMock.Setup(g => g.GetEpisodeBySeries(1)).Returns(new List<Game>());
            _biosServiceMock.Setup(b => b.GetCatalog("ps1")).Returns(new List<BiosFile>
            {
                new BiosFile
                {
                    FileName = "scph5501.bin",
                    IsVerified = true,
                    ResolvedPath = "roms/ps1/BIOS/scph5501.bin",
                    FullPath = "/roms/ps1/BIOS/scph5501.bin"
                }
            });

            List<SdCardExportItem> capturedItems = null;
            _exporterMock
                .Setup(e => e.ExportToSdCard(
                    It.IsAny<SdCardDeviceProfile>(),
                    It.IsAny<string>(),
                    It.IsAny<IEnumerable<SdCardExportItem>>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>()))
                .Callback<SdCardDeviceProfile, string, IEnumerable<SdCardExportItem>, bool, bool, bool>(
                    (_, _, items, _, _, _) => capturedItems = items.ToList())
                .Returns(new SdCardExportResult { ExportedCount = 1 });

            var response = _subject.ExportFromLibrary(new SdCardLibraryExportRequestResource
            {
                Profile = SdCardDeviceProfile.MiSTer,
                PlatformIds = new List<int> { 1 },
                TargetMountPath = "/mnt/sd",
                IncludeBios = true
            });

            response.Result.Should().BeOfType<OkObjectResult>();
            capturedItems.Should().HaveCount(1);
            capturedItems[0].IsBios.Should().BeTrue();
            capturedItems[0].SourceFilePath.Should().Be("/roms/ps1/BIOS/scph5501.bin");
        }

        [Test]
        public void ExportFromLibrary_should_filter_verified_retail_and_monitored()
        {
            var platform = new Platform
            {
                Id = 2,
                Title = "Super Nintendo",
                TitleSlug = "snes",
                Path = "/roms/snes",
                Monitored = true,
                Seasons = new List<Region>
                {
                    new Region { RegionNumber = GameCatalogProxy.RegionUsa, Monitored = true },
                    new Region { RegionNumber = GameCatalogProxy.RegionRomHacks, Monitored = false }
                }
            };

            var files = new List<RomFile>
            {
                new RomFile { Id = 10, PlatformId = 2, RegionNumber = GameCatalogProxy.RegionUsa, RelativePath = "US/Mario.sfc" },
                new RomFile { Id = 11, PlatformId = 2, RegionNumber = GameCatalogProxy.RegionRomHacks, RelativePath = "ROM Hacks/Mario Hack.sfc" },
                new RomFile { Id = 12, PlatformId = 2, RegionNumber = GameCatalogProxy.RegionUsa, RelativePath = "US/Unmonitored.sfc" }
            };

            var games = new List<Game>
            {
                new Game { Id = 100, PlatformId = 2, RomFileId = 10, Title = "Mario", Monitored = true },
                new Game { Id = 101, PlatformId = 2, RomFileId = 11, Title = "Mario Hack", Monitored = true },
                new Game { Id = 102, PlatformId = 2, RomFileId = 12, Title = "Unmonitored", Monitored = false }
            };

            _platformServiceMock.Setup(s => s.GetSeries(2)).Returns(platform);
            _mediaFileServiceMock.Setup(m => m.GetFilesBySeries(2)).Returns(files);
            _gameServiceMock.Setup(g => g.GetEpisodeBySeries(2)).Returns(games);

            List<SdCardExportItem> capturedItems = null;
            _exporterMock
                .Setup(e => e.ExportToSdCard(
                    It.IsAny<SdCardDeviceProfile>(),
                    It.IsAny<string>(),
                    It.IsAny<IEnumerable<SdCardExportItem>>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>()))
                .Callback<SdCardDeviceProfile, string, IEnumerable<SdCardExportItem>, bool, bool, bool>(
                    (_, _, items, _, _, _) => capturedItems = items.ToList())
                .Returns(new SdCardExportResult { ExportedCount = 1 });

            _subject.ExportFromLibrary(new SdCardLibraryExportRequestResource
            {
                Profile = SdCardDeviceProfile.MiSTer,
                PlatformIds = new List<int> { 2 },
                TargetMountPath = "/mnt/sd",
                ExportFilter = "verifiedRetail"
            });

            capturedItems.Select(i => i.GameTitle).Should().BeEquivalentTo(new[] { "Mario", "Unmonitored" });

            _subject.ExportFromLibrary(new SdCardLibraryExportRequestResource
            {
                Profile = SdCardDeviceProfile.MiSTer,
                PlatformIds = new List<int> { 2 },
                TargetMountPath = "/mnt/sd",
                ExportFilter = "monitored"
            });

            capturedItems.Select(i => i.GameTitle).Should().BeEquivalentTo(new[] { "Mario" });
        }

        [Test]
        public void ExportFromLibrary_should_apply_1g1r_1g1r_per_region_and_completionist_modes()
        {
            var platform = new Platform
            {
                Id = 3,
                Title = "Nintendo 64",
                TitleSlug = "n64",
                Path = "/roms/n64",
                Monitored = true
            };

            var files = new List<RomFile>
            {
                new RomFile { Id = 20, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionUsa, RelativePath = "US/Castlevania.zip" },
                new RomFile { Id = 21, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionUsa, RelativePath = "US/Castlevania (Rev 2).zip" },
                new RomFile { Id = 22, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionUsa, RelativePath = "US/Castlevania (Proto).zip" },
                new RomFile { Id = 23, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionEurope, RelativePath = "EUR/Castlevania.zip" },
                new RomFile { Id = 24, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionJapan, RelativePath = "JPN/Castlevania.zip" },
                new RomFile { Id = 25, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionRomHacks, RelativePath = "ROM Hacks/Castlevania (Hack).zip" },
                new RomFile { Id = 26, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionUsa, RelativePath = "US/Final Fantasy VII (Disc 1).chd" },
                new RomFile { Id = 27, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionUsa, RelativePath = "US/Final Fantasy VII (Disc 2).chd" },
                new RomFile { Id = 28, PlatformId = 3, RegionNumber = GameCatalogProxy.RegionEurope, RelativePath = "EUR/Final Fantasy VII (Disc 1).chd" }
            };

            var games = new List<Game>
            {
                new Game { Id = 200, PlatformId = 3, RomFileId = 20, Title = "Castlevania", FinaleType = "Retail (v1.0)" },
                new Game { Id = 201, PlatformId = 3, RomFileId = 21, Title = "Castlevania", FinaleType = "Rev 2" },
                new Game { Id = 202, PlatformId = 3, RomFileId = 22, Title = "Castlevania", FinaleType = "Proto" },
                new Game { Id = 203, PlatformId = 3, RomFileId = 23, Title = "Castlevania", FinaleType = "Retail (v1.0)" },
                new Game { Id = 204, PlatformId = 3, RomFileId = 24, Title = "Castlevania", FinaleType = "Retail (v1.0)" },
                new Game { Id = 205, PlatformId = 3, RomFileId = 25, Title = "Castlevania", FinaleType = "Hack" },
                new Game { Id = 206, PlatformId = 3, RomFileId = 26, Title = "Final Fantasy VII", FinaleType = "Disc 1" },
                new Game { Id = 207, PlatformId = 3, RomFileId = 27, Title = "Final Fantasy VII", FinaleType = "Disc 2" },
                new Game { Id = 208, PlatformId = 3, RomFileId = 28, Title = "Final Fantasy VII", FinaleType = "Disc 1" }
            };

            _platformServiceMock.Setup(s => s.GetSeries(3)).Returns(platform);
            _mediaFileServiceMock.Setup(m => m.GetFilesBySeries(3)).Returns(files);
            _gameServiceMock.Setup(g => g.GetEpisodeBySeries(3)).Returns(games);

            List<SdCardExportItem> capturedItems = null;
            _exporterMock
                .Setup(e => e.ExportToSdCard(
                    It.IsAny<SdCardDeviceProfile>(),
                    It.IsAny<string>(),
                    It.IsAny<IEnumerable<SdCardExportItem>>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>()))
                .Callback<SdCardDeviceProfile, string, IEnumerable<SdCardExportItem>, bool, bool, bool>(
                    (_, _, items, _, _, _) => capturedItems = items.ToList())
                .Returns(new SdCardExportResult { ExportedCount = 1 });

            // Verified Retail + 1G1R per Region: best US (Rev 2), EUR, JPN, plus both US discs & EUR disc 1; excludes ROM Hacks, US v1.0, US Proto
            _subject.ExportFromLibrary(new SdCardLibraryExportRequestResource
            {
                Profile = SdCardDeviceProfile.MiSTer,
                PlatformIds = new List<int> { 3 },
                TargetMountPath = "/mnt/sd",
                ExportFilter = "verifiedRetail",
                DeduplicationMode = "1g1rPerRegion"
            });

            capturedItems.Select(i => i.SourceFilePath.Replace('\\', '/')).Should().BeEquivalentTo(new[]
            {
                "/roms/n64/US/Castlevania (Rev 2).zip",
                "/roms/n64/EUR/Castlevania.zip",
                "/roms/n64/JPN/Castlevania.zip",
                "/roms/n64/US/Final Fantasy VII (Disc 1).chd",
                "/roms/n64/US/Final Fantasy VII (Disc 2).chd",
                "/roms/n64/EUR/Final Fantasy VII (Disc 1).chd"
            });

            // Verified Retail + 1G1R: only preferred region (US) Castlevania (Rev 2) and both US Final Fantasy VII discs
            _subject.ExportFromLibrary(new SdCardLibraryExportRequestResource
            {
                Profile = SdCardDeviceProfile.MiSTer,
                PlatformIds = new List<int> { 3 },
                TargetMountPath = "/mnt/sd",
                ExportFilter = "verifiedRetail",
                DeduplicationMode = "1g1r"
            });

            capturedItems.Select(i => i.SourceFilePath.Replace('\\', '/')).Should().BeEquivalentTo(new[]
            {
                "/roms/n64/US/Castlevania (Rev 2).zip",
                "/roms/n64/US/Final Fantasy VII (Disc 1).chd",
                "/roms/n64/US/Final Fantasy VII (Disc 2).chd"
            });

            // Completionist + Verified Retail: all 8 retail files (excluding ROM Hack)
            _subject.ExportFromLibrary(new SdCardLibraryExportRequestResource
            {
                Profile = SdCardDeviceProfile.MiSTer,
                PlatformIds = new List<int> { 3 },
                TargetMountPath = "/mnt/sd",
                ExportFilter = "verifiedRetail",
                DeduplicationMode = "completionist"
            });

            capturedItems.Should().HaveCount(8);
        }
    }
}
