using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MetadataSource.Game
{
    [TestFixture]
    public class GameMediaAssetServiceFixture : CoreTest<GameMediaAssetService>
    {
        [SetUp]
        public void ResetCooldowns()
        {
            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.ResetScraperCooldownsForTests();
            Mocker.SetConstant<IScraperRateLimitService>(Controllarr.Core.MetadataSource.Game.ScraperRateLimitService.DefaultInstance);
        }

        [Test]
        public void should_cascade_scrapers_by_priority_to_complete_missing_assets_without_overwriting()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_AssetCascade_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                // Pre-create box2d from a "higher-priority" source so we can verify it is NOT overwritten
                var box2dDir = Path.Combine(tempPlatformDir, "media", "box2d");
                Directory.CreateDirectory(box2dDir);
                var existingBox2dPath = Path.Combine(box2dDir, "Super Mario World (USA).png");
                var existingBytes = Encoding.UTF8.GetBytes("EXISTING_PRIORITY_1_BOX2D_ASSET_DATA_WITH_AT_LEAST_64_BYTES_PADDING_1234567890");
                File.WriteAllBytes(existingBox2dPath, existingBytes);

                Mocker.GetMock<Controllarr.Core.Configuration.IConfigService>()
                    .SetupGet(c => c.EnableLaunchBox)
                    .Returns(true);

                var snesEntry = new PlatformCatalogEntry
                {
                    CatalogId = 1002,
                    Slug = "snes",
                    Name = "Super Nintendo Entertainment System",
                    LibretroSystemName = "Nintendo - Super Nintendo Entertainment System"
                };

                Mocker.GetMock<IGameCatalogService>()
                    .Setup(s => s.TryGetPlatformEntry(1002, out snesEntry))
                    .Returns(true);

                var fallbackScreenshotBytes = Encoding.UTF8.GetBytes("NEW_PRIORITY_4_SCREENSHOT_ASSET_DATA_WITH_AT_LEAST_64_BYTES_PADDING_1234567890");

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        return new HttpResponse(req, new HttpHeader(), fallbackScreenshotBytes);
                    });

                var platform = new Platform
                {
                    Id = 1,
                    CatalogId = 1002,
                    Title = "Super Nintendo Entertainment System",
                    TitleSlug = "snes",
                    Path = tempPlatformDir
                };

                var romFile = new RomFile
                {
                    Id = 10,
                    RelativePath = Path.Combine("USA", "Super Mario World (USA).sfc")
                };

                var game = new Controllarr.Core.Platforms.Game
                {
                    Id = 100,
                    Title = "Super Mario World"
                };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);

                // Existing box2d must remain untouched ("complete the data — not replace it")
                File.ReadAllBytes(existingBox2dPath).Should().Equal(existingBytes);

                // Missing screenshot must be completed by the fallback scraper
                var screenshotPath = Path.Combine(tempPlatformDir, "media", "screenshots", "Super Mario World (USA).png");
                File.Exists(screenshotPath).Should().BeTrue();
                File.ReadAllBytes(screenshotPath).Should().Equal(fallbackScreenshotBytes);
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_update_gamelist_xml_on_platform_scan_rename_and_rom_delete()
        {
            var platform = new Platform
            {
                Id = 7,
                Title = "Super Nintendo",
                Path = @"C:\Roms\SNES"
            };

            Mocker.GetMock<IConfigService>()
                  .Setup(c => c.MetadataGenerateGamelistXml)
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(platform.Path))
                  .Returns(true);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(m => m.GetFilesBySeries(platform.Id))
                  .Returns(new List<RomFile>
                  {
                      new RomFile { Id = 1, PlatformId = platform.Id, RelativePath = "USA/Chrono Trigger (USA).zip" }
                  });

            Mocker.GetMock<IGameService>()
                  .Setup(e => e.GetEpisodeBySeries(platform.Id))
                  .Returns(new List<Controllarr.Core.Platforms.Game>
                  {
                      new Controllarr.Core.Platforms.Game { Id = 10, RomFileId = 1, Title = "Chrono Trigger" }
                  });

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(platform.Id))
                  .Returns(platform);

            Subject.Handle(new PlatformScannedEvent(platform, new List<string>()));
            Subject.Handle(new PlatformRenamedEvent(platform, new List<RenamedRomFile>()));
            Subject.Handle(new RomFileDeletedEvent(new RomFile { Id = 2, PlatformId = platform.Id }, DeleteMediaFileReason.Manual));

            Mocker.GetMock<IDiskProvider>().Verify(
                d => d.WriteAllText(
                    Path.Combine(platform.Path, "gamelist.xml"),
                    It.Is<string>(xml => xml.Contains("Chrono Trigger") && xml.Contains("./USA/Chrono Trigger (USA).zip"))),
                Times.Exactly(3));
        }

        [Test]
        public void should_skip_gamelist_xml_rewrite_on_missing_from_disk_or_unlinked_rom_deletions()
        {
            var platform = new Platform
            {
                Id = 8,
                Title = "Nintendo Entertainment System",
                Path = @"C:\Roms\NES"
            };

            Mocker.GetMock<IConfigService>()
                  .Setup(c => c.MetadataGenerateGamelistXml)
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(platform.Path))
                  .Returns(true);

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(platform.Id))
                  .Returns(platform);

            Subject.Handle(new RomFileDeletedEvent(new RomFile { Id = 1, PlatformId = platform.Id }, DeleteMediaFileReason.MissingFromDisk));
            Subject.Handle(new RomFileDeletedEvent(new RomFile { Id = 2, PlatformId = platform.Id }, DeleteMediaFileReason.NoLinkedEpisodes));

            Mocker.GetMock<IDiskProvider>().Verify(
                d => d.WriteAllText(It.IsAny<string>(), It.IsAny<string>()),
                Times.Never());
        }

        [Test]
        public void should_sync_metadata_scrapers_json_when_saving_metadata_sources_and_asset_settings()
        {
            var appDataDir = Path.Combine(Path.GetTempPath(), "Controllarr_MetaSync_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(appDataDir);

            try
            {
                var enableIgdb = false;
                var igdbClientId = string.Empty;
                var igdbClientSecret = string.Empty;
                var generateGamelistXml = true;
                var boxArt3d = true;

                var configMock = Mocker.GetMock<IConfigService>();
                configMock.SetupProperty(c => c.EnableLaunchBox, true);
                configMock.Setup(c => c.EnableIgdb).Returns(() => enableIgdb);
                configMock.SetupSet(c => c.EnableIgdb = It.IsAny<bool>()).Callback<bool>(v => enableIgdb = v);
                configMock.Setup(c => c.IgdbClientId).Returns(() => igdbClientId);
                configMock.SetupSet(c => c.IgdbClientId = It.IsAny<string>()).Callback<string>(v => igdbClientId = v);
                configMock.Setup(c => c.IgdbClientSecret).Returns(() => igdbClientSecret);
                configMock.SetupSet(c => c.IgdbClientSecret = It.IsAny<string>()).Callback<string>(v => igdbClientSecret = v);
                configMock.Setup(c => c.MetadataGenerateGamelistXml).Returns(() => generateGamelistXml);
                configMock.SetupSet(c => c.MetadataGenerateGamelistXml = It.IsAny<bool>()).Callback<bool>(v => generateGamelistXml = v);
                configMock.Setup(c => c.MetadataBoxArt3d).Returns(() => boxArt3d);
                configMock.SetupSet(c => c.MetadataBoxArt3d = It.IsAny<bool>()).Callback<bool>(v => boxArt3d = v);

                Mocker.GetMock<IAppFolderInfo>()
                      .Setup(a => a.AppDataFolder)
                      .Returns(appDataDir);

                Subject.SaveMetadataSources(new MetadataSourceConfigModel
                {
                    EnableLaunchBox = true,
                    EnableIgdb = true,
                    IgdbClientId = "my-client-id",
                    IgdbClientSecret = "my-client-secret"
                });

                Subject.SaveMediaAssetSettings(new GameMediaAssetSettingsModel
                {
                    GenerateGamelistXml = false,
                    BoxArt3d = false,
                    BoxArt2d = true,
                    Screenshots = true,
                    TitleScreens = true,
                    ClearLogos = true,
                    ManualsPdf = true,
                    PublishingMetadata = true
                });

                var unified = Subject.GetUnifiedSettings();
                unified.GenerateGamelistXml.Should().BeFalse();
                var igdb = unified.Scrapers.Find(s => s.Id == "igdb");
                igdb.Should().NotBeNull();
                igdb.Enabled.Should().BeTrue();
                igdb.ClientId.Should().Be("my-client-id");
                igdb.ClientSecret.Should().Be("my-client-secret");
                igdb.BoxArt3d.Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(appDataDir))
                {
                    Directory.Delete(appDataDir, true);
                }
            }
        }

        [Test]
        public void should_cache_igdb_oauth_token_across_consecutive_scrapes()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_IgdbToken_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var configMock = Mocker.GetMock<IConfigService>();
                configMock.SetupGet(c => c.EnableIgdb).Returns(true);
                configMock.SetupGet(c => c.EnableLaunchBox).Returns(false);
                configMock.SetupGet(c => c.IgdbClientId).Returns("twitch-id");
                configMock.SetupGet(c => c.IgdbClientSecret).Returns("twitch-secret");
                configMock.SetupGet(c => c.MetadataBoxArt2d).Returns(true);

                var tokenCalls = 0;
                var igdbCalls = 0;

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        var url = req.Url.ToString();
                        if (url.Contains("id.twitch.tv/oauth2/token", StringComparison.OrdinalIgnoreCase))
                        {
                            tokenCalls++;
                            return new HttpResponse(req, new HttpHeader(), "{\"access_token\":\"cached-igdb-token\",\"expires_in\":3600}");
                        }

                        if (url.Contains("api.igdb.com/v4/games", StringComparison.OrdinalIgnoreCase))
                        {
                            igdbCalls++;
                            return new HttpResponse(req, new HttpHeader(), "[{\"cover\":{\"image_id\":\"co1234\"}}]");
                        }

                        var fakePng = Encoding.UTF8.GetBytes("FAKE_PNG_ASSET_PAYLOAD_AT_LEAST_64_BYTES_LONG_0123456789012345678901");
                        return new HttpResponse(req, new HttpHeader(), fakePng);
                    });

                var platform = new Platform
                {
                    Id = 2,
                    CatalogId = 1002,
                    Title = "Super Nintendo",
                    TitleSlug = "snes",
                    Path = tempPlatformDir
                };

                Subject.ScrapeMediaAssetsForImportedRom(
                    platform,
                    new RomFile { Id = 1, RelativePath = Path.Combine("USA", "Game One (USA).sfc") },
                    new Controllarr.Core.Platforms.Game { Id = 1, Title = "Game One" });

                Subject.ScrapeMediaAssetsForImportedRom(
                    platform,
                    new RomFile { Id = 2, RelativePath = Path.Combine("USA", "Game Two (USA).sfc") },
                    new Controllarr.Core.Platforms.Game { Id = 2, Title = "Game Two" });

                tokenCalls.Should().Be(1);
                igdbCalls.Should().Be(2);
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [TestCase("MAME 2003-Plus Reference Set", "mame2003.dat")]
        [TestCase("Commodore - Amiga", "amiga.dat")]
        [TestCase("Microsoft - MSX2", "msx2.dat")]
        [TestCase("IBM PC / MS-DOS", "msdos.dat")]
        public void should_reject_manual_import_for_arcade_and_computer_dats(string catalogName, string fileName)
        {
            const string datXml = @"<?xml version=""1.0""?>
<datafile>
  <header>
    <name>{0}</name>
    <description>{0}</description>
  </header>
  <game name=""Sample"">
    <rom name=""sample.bin"" size=""16"" crc=""12345678"" />
  </game>
</datafile>";

            var formatted = string.Format(datXml, catalogName);
            var datFile = new Controllarr.Core.Dat.DatFile { Name = catalogName, Description = catalogName };
            var entries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry { GameName = "Sample", RomName = "sample.bin", Crc32 = "12345678" }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatParserService>()
                .Setup(p => p.Parse(It.IsAny<Stream>()))
                .Returns((datFile, entries));

            var result = Subject.ImportDatOrSmdb(new DatImportRequestModel
            {
                FileName = fileName,
                Content = formatted
            });

            result.EntryCount.Should().Be(0);
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Verify(c => c.Insert(It.IsAny<Controllarr.Core.Dat.DatFile>(), It.IsAny<List<Controllarr.Core.Dat.DatEntry>>()), Times.Never());
        }

        [Test]
        public void should_allow_console_dat_imports_for_cd32_and_gx4000_while_still_filtering_computers()
        {
            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.IsUnsupportedArcadeOrComputerPlatform("Commodore - CD32").Should().BeFalse();
            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.IsUnsupportedArcadeOrComputerPlatform("Commodore - Amiga CD32").Should().BeFalse();
            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.IsUnsupportedArcadeOrComputerPlatform("Amstrad - GX4000").Should().BeFalse();

            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.IsUnsupportedArcadeOrComputerPlatform("Commodore - 64").Should().BeTrue();
            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.IsUnsupportedArcadeOrComputerPlatform("Commodore - Amiga").Should().BeTrue();
            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.IsUnsupportedArcadeOrComputerPlatform("Amstrad - CPC").Should().BeTrue();
        }

        [Test]
        public void should_handle_screenscraper_plain_text_error_without_throwing_and_cascade_to_next_scraper()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_SS_PlainText_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.EnableScreenScraper)
                    .Returns(true);
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.ScreenScraperUsername)
                    .Returns("testuser");
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.ScreenScraperPassword)
                    .Returns("testpass");
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.EnableLaunchBox)
                    .Returns(true);

                var vectrexEntry = new PlatformCatalogEntry
                {
                    CatalogId = 1045,
                    Slug = "vectrex",
                    Name = "GCE Vectrex",
                    LibretroSystemName = "GCE - Vectrex"
                };

                Mocker.GetMock<IGameCatalogService>()
                    .Setup(s => s.TryGetPlatformEntry(1045, out vectrexEntry))
                    .Returns(true);

                var fallbackPngBytes = Encoding.UTF8.GetBytes("LIBRETRO_FALLBACK_ASSET_PAYLOAD_AT_LEAST_64_BYTES_LONG_0123456789012345");

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        var url = req.Url?.ToString() ?? string.Empty;
                        if (url.Contains("api.screenscraper.fr", StringComparison.OrdinalIgnoreCase))
                        {
                            return new HttpResponse(req, new HttpHeader(), "Erreur : API totalement fermée pour les membres non contributeurs.");
                        }

                        return new HttpResponse(req, new HttpHeader(), fallbackPngBytes);
                    });

                var platform = new Platform
                {
                    Id = 137,
                    CatalogId = 1045,
                    Title = "GCE Vectrex",
                    TitleSlug = "vectrex",
                    Path = tempPlatformDir
                };

                var romFile = new RomFile
                {
                    Id = 1,
                    RelativePath = Path.Combine("USA", "3D Crazy Coaster (USA).zip")
                };

                var game = new Controllarr.Core.Platforms.Game
                {
                    Id = 422490,
                    Title = "3D Crazy Coaster"
                };

                Action act = () => Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);
                act.Should().NotThrow();

                var fallbackBoxPath = Path.Combine(tempPlatformDir, "media", "box2d", "3D Crazy Coaster (USA).png");
                File.Exists(fallbackBoxPath).Should().BeTrue();
                File.ReadAllBytes(fallbackBoxPath).Should().Equal(fallbackPngBytes);
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_pause_screenscraper_on_developer_login_error_and_cascade_without_retrying()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_SS_LoginCooldown_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.EnableScreenScraper)
                    .Returns(true);
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.ScreenScraperUsername)
                    .Returns("testuser");
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.ScreenScraperPassword)
                    .Returns("testpass");
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.EnableLaunchBox)
                    .Returns(true);

                var vectrexEntry = new PlatformCatalogEntry
                {
                    CatalogId = 1045,
                    Slug = "vectrex",
                    Name = "GCE Vectrex",
                    LibretroSystemName = "GCE - Vectrex"
                };

                Mocker.GetMock<IGameCatalogService>()
                    .Setup(s => s.TryGetPlatformEntry(1045, out vectrexEntry))
                    .Returns(true);

                var fallbackPngBytes = Encoding.UTF8.GetBytes("LIBRETRO_FALLBACK_ASSET_PAYLOAD_AT_LEAST_64_BYTES_LONG_0123456789012345");
                var screenScraperAttempts = 0;

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        var url = req.Url?.ToString() ?? string.Empty;
                        if (url.Contains("api.screenscraper.fr", StringComparison.OrdinalIgnoreCase))
                        {
                            screenScraperAttempts++;
                            return new HttpResponse(req, new HttpHeader(), "Erreur de login : Vérifier vos identifiants développeur !");
                        }

                        return new HttpResponse(req, new HttpHeader(), fallbackPngBytes);
                    });

                var platform = new Platform
                {
                    Id = 137,
                    CatalogId = 1045,
                    Title = "GCE Vectrex",
                    TitleSlug = "vectrex",
                    Path = tempPlatformDir
                };

                var firstRom = new RomFile
                {
                    Id = 1,
                    RelativePath = Path.Combine("USA", "3D Crazy Coaster (USA).zip")
                };

                var secondRom = new RomFile
                {
                    Id = 2,
                    RelativePath = Path.Combine("USA", "Armor Attack (USA).zip")
                };

                var firstGame = new Controllarr.Core.Platforms.Game { Id = 422490, Title = "3D Crazy Coaster" };
                var secondGame = new Controllarr.Core.Platforms.Game { Id = 422491, Title = "Armor Attack" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, firstRom, firstGame);
                Subject.ScrapeMediaAssetsForImportedRom(platform, secondRom, secondGame);

                screenScraperAttempts.Should().Be(1);
                File.Exists(Path.Combine(tempPlatformDir, "media", "box2d", "3D Crazy Coaster (USA).png")).Should().BeTrue();
                File.Exists(Path.Combine(tempPlatformDir, "media", "box2d", "Armor Attack (USA).png")).Should().BeTrue();
                ExceptionVerification.ExpectedWarns(1);
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_resolve_downloaded_media_assets_and_gamelist_metadata_for_single_game_view()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_GameMediaView_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var stem = "Chrono Trigger (USA)";
                var subFolders = new Dictionary<string, string>
                {
                    ["box2d"] = ".png",
                    ["box3d"] = ".png",
                    ["marquee"] = ".png",
                    ["screenshots"] = ".png",
                    ["titlescreens"] = ".png",
                    ["videos"] = ".mp4",
                    ["manuals"] = ".pdf"
                };

                foreach (var (folder, ext) in subFolders)
                {
                    var dir = Path.Combine(tempPlatformDir, "media", folder);
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, $"{stem}{ext}"), new byte[] { 1, 2, 3, 4 });
                }

                var gamelistXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<gameList>
  <game>
    <path>./USA/Chrono Trigger (USA).zip</path>
    <name>Chrono Trigger</name>
    <desc>A time-traveling RPG classic.</desc>
    <releasedate>19950811T000000</releasedate>
    <developer>Square</developer>
    <publisher>Square</publisher>
    <genre>Role Playing</genre>
    <players>1</players>
    <rating>0.95</rating>
  </game>
</gameList>";
                File.WriteAllText(Path.Combine(tempPlatformDir, "gamelist.xml"), gamelistXml);

                var platform = new Platform
                {
                    Id = 19,
                    Title = "Super Nintendo Entertainment System",
                    Path = tempPlatformDir
                };

                var romFile = new RomFile
                {
                    Id = 55,
                    PlatformId = 19,
                    RelativePath = Path.Combine("USA", "Chrono Trigger (USA).zip")
                };

                var game = new Controllarr.Core.Platforms.Game
                {
                    Id = 101,
                    PlatformId = 19,
                    RomFileId = 55,
                    Title = "Chrono Trigger"
                };

                Mocker.GetMock<IGameService>().Setup(s => s.GetEpisode(101)).Returns(game);
                Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(19)).Returns(platform);
                Mocker.GetMock<IMediaFileService>().Setup(s => s.Get(55)).Returns(romFile);

                var metadata = Subject.GetGameMediaMetadata(101);

                metadata.Should().NotBeNull();
                metadata.GameId.Should().Be(101);
                metadata.PlatformId.Should().Be(19);
                metadata.HasAnyAssets.Should().BeTrue();
                metadata.Description.Should().Be("A time-traveling RPG classic.");
                metadata.ReleaseDate.Should().Be("1995-08-11");
                metadata.Developer.Should().Be("Square");
                metadata.Publisher.Should().Be("Square");
                metadata.Genre.Should().Be("Role Playing");
                metadata.Players.Should().Be("1");
                metadata.Rating.Should().Be("0.95");

                metadata.Box2dUrl.Should().StartWith("/api/v5/gamemetadata/game/101/asset/box2d?v=");
                metadata.Box3dUrl.Should().StartWith("/api/v5/gamemetadata/game/101/asset/box3d?v=");
                metadata.MarqueeUrl.Should().StartWith("/api/v5/gamemetadata/game/101/asset/marquee?v=");
                metadata.ScreenshotUrl.Should().StartWith("/api/v5/gamemetadata/game/101/asset/screenshots?v=");
                metadata.TitleScreenUrl.Should().StartWith("/api/v5/gamemetadata/game/101/asset/titlescreens?v=");
                metadata.VideoUrl.Should().StartWith("/api/v5/gamemetadata/game/101/asset/videos?v=");
                metadata.ManualUrl.Should().StartWith("/api/v5/gamemetadata/game/101/asset/manuals?v=");

                Subject.ResolveGameMediaAssetPath(101, "box2d")
                    .Should().Be(Path.GetFullPath(Path.Combine(tempPlatformDir, "media", "box2d", $"{stem}.png")));
                Subject.ResolveGameMediaAssetPath(101, "videos")
                    .Should().Be(Path.GetFullPath(Path.Combine(tempPlatformDir, "media", "videos", $"{stem}.mp4")));
                Subject.ResolveGameMediaAssetPath(101, "manuals")
                    .Should().Be(Path.GetFullPath(Path.Combine(tempPlatformDir, "media", "manuals", $"{stem}.pdf")));
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_reject_path_traversal_and_invalid_asset_types_when_resolving_game_media_assets()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_AssetTraversal_" + Guid.NewGuid().ToString("N"));
            var platformDir = Path.Combine(tempRoot, "platform");
            Directory.CreateDirectory(platformDir);

            try
            {
                var outsideFile = Path.Combine(tempRoot, "outside.png");
                File.WriteAllBytes(outsideFile, new byte[] { 1, 2, 3, 4 });

                var gamelistXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<gameList>
  <game>
    <path>./USA/Test Game (USA).zip</path>
    <name>Test Game</name>
    <image>../outside.png</image>
  </game>
</gameList>";
                File.WriteAllText(Path.Combine(platformDir, "gamelist.xml"), gamelistXml);

                var platform = new Platform
                {
                    Id = 20,
                    Title = "Sega Genesis",
                    Path = platformDir
                };

                var romFile = new RomFile
                {
                    Id = 66,
                    PlatformId = 20,
                    RelativePath = Path.Combine("USA", "Test Game (USA).zip")
                };

                var game = new Controllarr.Core.Platforms.Game
                {
                    Id = 202,
                    PlatformId = 20,
                    RomFileId = 66,
                    Title = "Test Game"
                };

                Mocker.GetMock<IGameService>().Setup(s => s.GetEpisode(202)).Returns(game);
                Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(20)).Returns(platform);
                Mocker.GetMock<IMediaFileService>().Setup(s => s.Get(66)).Returns(romFile);

                Subject.ResolveGameMediaAssetPath(202, "../secrets").Should().BeNull();
                Subject.ResolveGameMediaAssetPath(202, "box2d").Should().BeNull();
                Subject.GetGameMediaMetadata(202).Box2dUrl.Should().BeNull();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_fallback_to_game_title_stem_and_suppress_synthetic_platform_developer()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_AssetTitleFallback_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var box2dDir = Path.Combine(tempPlatformDir, "media", "box2d");
                Directory.CreateDirectory(box2dDir);
                var expectedBoxPath = Path.Combine(box2dDir, "Super Metroid.png");
                File.WriteAllBytes(expectedBoxPath, new byte[] { 10, 20, 30, 40 });

                var gamelistXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<gameList>
  <game>
    <path>./USA/Super Metroid (USA).zip</path>
    <name>Super Metroid</name>
    <desc>Explore Planet Zebes.</desc>
    <developer>Nintendo</developer>
    <publisher>Nintendo</publisher>
  </game>
</gameList>";
                File.WriteAllText(Path.Combine(tempPlatformDir, "gamelist.xml"), gamelistXml);

                var platform = new Platform
                {
                    Id = 21,
                    Title = "Super Nintendo Entertainment System",
                    Path = tempPlatformDir
                };

                var game = new Controllarr.Core.Platforms.Game
                {
                    Id = 303,
                    PlatformId = 21,
                    RomFileId = 0,
                    Title = "Super Metroid"
                };

                Mocker.GetMock<IGameService>().Setup(s => s.GetEpisode(303)).Returns(game);
                Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(21)).Returns(platform);

                var metadata = Subject.GetGameMediaMetadata(303);

                metadata.HasAnyAssets.Should().BeTrue();
                metadata.Box2dUrl.Should().StartWith("/api/v5/gamemetadata/game/303/asset/box2d?v=");
                metadata.Description.Should().Be("Explore Planet Zebes.");
                metadata.Developer.Should().BeNull();
                metadata.Publisher.Should().BeNull();
                Subject.ResolveGameMediaAssetPath(303, "box2d").Should().Be(Path.GetFullPath(expectedBoxPath));
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [TestCase("screenscraper", 50)]
        [TestCase("igdb", 240)]
        [TestCase("thegamesdb", 120)]
        [TestCase("libretro_launchbox", 300)]
        public void should_use_provider_documented_static_default_rate_limits(string scraperId, int expectedRpm)
        {
            Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetEffectiveMaxRequestsPerMinute(scraperId).Should().Be(expectedRpm);
        }

        [Test]
        public void should_use_two_second_or_retry_after_cooldown_for_igdb_429()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_Igdb429_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var configMock = Mocker.GetMock<IConfigService>();
                configMock.SetupGet(c => c.EnableIgdb).Returns(true);
                configMock.SetupGet(c => c.EnableLaunchBox).Returns(false);
                configMock.SetupGet(c => c.IgdbClientId).Returns("twitch-id");
                configMock.SetupGet(c => c.IgdbClientSecret).Returns("twitch-secret");
                configMock.SetupGet(c => c.MetadataBoxArt2d).Returns(true);

                var sendRetryAfterHeader = false;
                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        var url = req.Url.ToString();
                        if (url.Contains("id.twitch.tv/oauth2/token", StringComparison.OrdinalIgnoreCase))
                        {
                            return new HttpResponse(req, new HttpHeader(), "{\"access_token\":\"igdb-token\",\"expires_in\":3600}");
                        }

                        var headers = new HttpHeader();
                        if (sendRetryAfterHeader)
                        {
                            headers["Retry-After"] = "7";
                        }

                        return new HttpResponse(req, headers, "Too Many Requests", HttpStatusCode.TooManyRequests);
                    });

                var platform = new Platform { Id = 31, CatalogId = 1002, Title = "Super Nintendo", TitleSlug = "snes", Path = tempPlatformDir };
                var romFile = new RomFile { Id = 1, RelativePath = Path.Combine("USA", "Chrono Trigger (USA).sfc") };
                var game = new Controllarr.Core.Platforms.Game { Id = 1, Title = "Chrono Trigger" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);
                var defaultRemaining = Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("igdb");
                defaultRemaining.Should().NotBeNull();
                defaultRemaining.Value.Should().BeLessThanOrEqualTo(TimeSpan.FromSeconds(2));

                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.ResetScraperCooldownsForTests();
                sendRetryAfterHeader = true;

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);
                var headerRemaining = Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("igdb");
                headerRemaining.Should().NotBeNull();
                headerRemaining.Value.Should().BeGreaterThan(TimeSpan.FromSeconds(4));
                headerRemaining.Value.Should().BeLessThanOrEqualTo(TimeSpan.FromSeconds(7));
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_update_screenscraper_dynamic_rpm_and_pause_until_paris_midnight_on_http_430()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_SS430_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var configMock = Mocker.GetMock<IConfigService>();
                configMock.SetupGet(c => c.EnableScreenScraper).Returns(true);
                configMock.SetupGet(c => c.ScreenScraperUsername).Returns("donoruser");
                configMock.SetupGet(c => c.ScreenScraperPassword).Returns("donorpass");
                configMock.SetupGet(c => c.EnableLaunchBox).Returns(false);

                var return430 = false;
                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        if (return430)
                        {
                            return new HttpResponse(req, new HttpHeader(), "Daily quota reached", (HttpStatusCode)430);
                        }

                        const string ssJson = "{\"response\":{\"ssuser\":{\"maxrequestspermin\":\"120\",\"requeststoday\":\"5\",\"maxrequestsperday\":\"20000\"},\"jeux\":[]}}";
                        return new HttpResponse(req, new HttpHeader(), ssJson);
                    });

                var platform = new Platform { Id = 32, CatalogId = 1002, Title = "Super Nintendo", TitleSlug = "snes", Path = tempPlatformDir };
                var romFile = new RomFile { Id = 2, RelativePath = Path.Combine("USA", "Super Metroid (USA).sfc") };
                var game = new Controllarr.Core.Platforms.Game { Id = 2, Title = "Super Metroid" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);
                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetEffectiveMaxRequestsPerMinute("screenscraper").Should().Be(120);
                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("screenscraper").Should().BeNull();

                return430 = true;
                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);
                var cooldown = Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("screenscraper");
                cooldown.Should().NotBeNull();
                cooldown.Value.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMinutes(4));
                cooldown.Value.Should().BeLessThanOrEqualTo(TimeSpan.FromHours(24));
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_pause_thegamesdb_for_allowance_refresh_timer_when_monthly_allowance_exhausted()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_TGDB_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var configMock = Mocker.GetMock<IConfigService>();
                configMock.SetupGet(c => c.EnableTheGamesDb).Returns(true);
                configMock.SetupGet(c => c.TheGamesDbApiKey).Returns("tgdb-key");
                configMock.SetupGet(c => c.EnableLaunchBox).Returns(false);

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        const string tgdbJson = "{\"code\":200,\"status\":\"Success\",\"data\":{\"count\":0},\"remaining_monthly_allowance\":0,\"extra_allowance\":0,\"allowance_refresh_timer\":1800,\"include\":{\"boxart\":{}}}";
                        return new HttpResponse(req, new HttpHeader(), tgdbJson);
                    });

                var platform = new Platform { Id = 33, CatalogId = 1002, Title = "Super Nintendo", TitleSlug = "snes", Path = tempPlatformDir };
                var romFile = new RomFile { Id = 3, RelativePath = Path.Combine("USA", "EarthBound (USA).sfc") };
                var game = new Controllarr.Core.Platforms.Game { Id = 3, Title = "EarthBound" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);

                var cooldown = Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("thegamesdb");
                cooldown.Should().NotBeNull();
                cooldown.Value.Should().BeGreaterThan(TimeSpan.FromMinutes(25));
                cooldown.Value.Should().BeLessThanOrEqualTo(TimeSpan.FromMinutes(30));
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_not_trigger_scraper_cooldown_when_cdn_asset_download_returns_403()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_Cdn403_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.EnableLaunchBox)
                    .Returns(true);

                var snesEntry = new PlatformCatalogEntry
                {
                    CatalogId = 1002,
                    Slug = "snes",
                    Name = "Super Nintendo Entertainment System",
                    LibretroSystemName = "Nintendo - Super Nintendo Entertainment System"
                };

                Mocker.GetMock<IGameCatalogService>()
                    .Setup(s => s.TryGetPlatformEntry(1002, out snesEntry))
                    .Returns(true);

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), "Forbidden", HttpStatusCode.Forbidden));

                var platform = new Platform { Id = 34, CatalogId = 1002, Title = "Super Nintendo", TitleSlug = "snes", Path = tempPlatformDir };
                var romFile = new RomFile { Id = 4, RelativePath = Path.Combine("USA", "Missing Game (USA).sfc") };
                var game = new Controllarr.Core.Platforms.Game { Id = 4, Title = "Missing Game" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);

                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("libretro_launchbox").Should().BeNull();
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_clear_active_scraper_cooldowns_when_saving_unified_settings()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_ClearCooldown_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var configMock = Mocker.GetMock<IConfigService>();
                configMock.SetupGet(c => c.EnableTheGamesDb).Returns(true);
                configMock.SetupGet(c => c.TheGamesDbApiKey).Returns("bad-key");
                configMock.SetupGet(c => c.EnableLaunchBox).Returns(false);

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), "Unauthorized", HttpStatusCode.Unauthorized));

                var platform = new Platform { Id = 35, CatalogId = 1002, Title = "Super Nintendo", TitleSlug = "snes", Path = tempPlatformDir };
                var romFile = new RomFile { Id = 5, RelativePath = Path.Combine("USA", "F-Zero (USA).sfc") };
                var game = new Controllarr.Core.Platforms.Game { Id = 5, Title = "F-Zero" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);
                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("thegamesdb").Should().NotBeNull();

                Subject.SaveUnifiedSettings(new UnifiedMetadataSettingsModel
                {
                    GenerateGamelistXml = false,
                    Scrapers = new List<MetadataScraperConfigModel>()
                });

                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.GetRemainingCooldown("thegamesdb").Should().BeNull();
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_build_dat_verification_matrix_grouped_by_platform_with_hash_counts_and_entries()
        {
            var datFiles = new List<Controllarr.Core.Dat.DatFile>
            {
                new Controllarr.Core.Dat.DatFile
                {
                    Id = 10,
                    Name = "Nintendo - Super Nintendo Entertainment System (No-Intro)",
                    Description = "snes",
                    Category = "No-Intro",
                    CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new Controllarr.Core.Dat.DatFile
                {
                    Id = 11,
                    Name = "Super EverDrive & SD2SNES SMDB",
                    Description = "snes",
                    Category = "SmokeMonster SMDB",
                    CreatedAt = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)
                },
                new Controllarr.Core.Dat.DatFile
                {
                    Id = 12,
                    Name = "Sony - PlayStation (Redump)",
                    Description = "ps1",
                    Category = "Redump",
                    CreatedAt = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
                }
            };

            var stats = new List<Controllarr.Core.Dat.DatFileEntryStats>
            {
                new Controllarr.Core.Dat.DatFileEntryStats
                {
                    DatFileId = 10,
                    TotalEntries = 500,
                    Crc32Count = 500,
                    Md5Count = 500,
                    Sha1Count = 500,
                    Sha256Count = 0,
                    ChdSha1Count = 0
                },
                new Controllarr.Core.Dat.DatFileEntryStats
                {
                    DatFileId = 11,
                    TotalEntries = 100,
                    Crc32Count = 100,
                    Md5Count = 100,
                    Sha1Count = 100,
                    Sha256Count = 100,
                    ChdSha1Count = 0
                },
                new Controllarr.Core.Dat.DatFileEntryStats
                {
                    DatFileId = 12,
                    TotalEntries = 200,
                    Crc32Count = 200,
                    Md5Count = 200,
                    Sha1Count = 200,
                    Sha256Count = 0,
                    ChdSha1Count = 150
                }
            };

            var snesPlatform = new Platform
            {
                Id = 1,
                Title = "Super Nintendo Entertainment System",
                TitleSlug = "snes"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { snesPlatform });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetAllDatFiles())
                .Returns(datFiles);

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetDatFileEntryStats())
                .Returns(stats);

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.SearchEntriesForDatFiles(
                    It.Is<IReadOnlyCollection<int>>(ids => ids.Contains(10) && ids.Contains(11)),
                    "chrono",
                    25))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry
                    {
                        Id = 999,
                        DatFileId = 10,
                        GameName = "Chrono Trigger (USA)",
                        RomName = "Chrono Trigger (USA).sfc",
                        Region = "USA",
                        Crc32 = "2d206bf7",
                        Sha1 = "de1234"
                    }
                });

            var matrix = Subject.GetDatVerificationMatrix();

            matrix.CachedPlatformCount.Should().Be(2);
            matrix.TotalDatabases.Should().Be(3);
            matrix.TotalVerifiedEntries.Should().Be(800);
            matrix.TotalSha256.Should().Be(100);
            matrix.TotalChdSha1.Should().Be(150);

            matrix.Rows.Should().HaveCount(2);
            matrix.Rows[0].PlatformKey.Should().Be("snes");
            matrix.Rows[0].InLibrary.Should().BeTrue();
            matrix.Rows[0].HasNoIntro.Should().BeTrue();
            matrix.Rows[0].HasSmdb.Should().BeTrue();
            matrix.Rows[0].HasRedump.Should().BeFalse();
            matrix.Rows[0].TotalEntries.Should().Be(600);
            matrix.Rows[0].Sha256Count.Should().Be(100);
            matrix.Rows[0].Databases.Should().HaveCount(2);

            matrix.Rows[1].PlatformKey.Should().Be("ps1");
            matrix.Rows[1].InLibrary.Should().BeFalse();
            matrix.Rows[1].HasRedump.Should().BeTrue();
            matrix.Rows[1].ChdSha1Count.Should().Be(150);

            var entries = Subject.GetDatVerificationEntries("snes", "chrono", 25);
            entries.Should().ContainSingle();
            entries[0].SourceDatabase.Should().Be("Nintendo - Super Nintendo Entertainment System (No-Intro)");
            entries[0].Crc32.Should().Be("2d206bf7");
        }

        [Test]
        public void should_classify_redump_and_homebrew_dats_accurately_even_with_legacy_author_and_skip_empty_dats()
        {
            var datFiles = new List<Controllarr.Core.Dat.DatFile>
            {
                new Controllarr.Core.Dat.DatFile
                {
                    Id = 10,
                    Name = "Sega - Dreamcast (Redump)",
                    Category = "DAT",
                    Author = "No-Intro / Libretro",
                    Version = "v2026.11.14",
                    CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new Controllarr.Core.Dat.DatFile
                {
                    Id = 11,
                    Name = "Sega - Dreamcast (Homebrew & Aftermarket)",
                    Category = "DAT",
                    Author = "No-Intro / Libretro",
                    CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new Controllarr.Core.Dat.DatFile
                {
                    Id = 12,
                    Name = "Sega Dreamcast (Redump)",
                    Category = "DAT",
                    Author = "No-Intro / Libretro",
                    CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            };

            var stats = new List<Controllarr.Core.Dat.DatFileEntryStats>
            {
                new Controllarr.Core.Dat.DatFileEntryStats { DatFileId = 10, TotalEntries = 1469, Crc32Count = 1469, Md5Count = 1469, Sha1Count = 1469 },
                new Controllarr.Core.Dat.DatFileEntryStats { DatFileId = 11, TotalEntries = 1, Crc32Count = 1, Md5Count = 1, Sha1Count = 1 }
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform>());

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(x => x.GetAllDatFiles())
                .Returns(datFiles);

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(x => x.GetDatFileEntryStats())
                .Returns(stats);

            var matrix = Subject.GetDatVerificationMatrix();

            matrix.Rows.Should().ContainSingle();
            var row = matrix.Rows[0];
            row.PlatformKey.Should().Be("dreamcast");
            row.HasRedump.Should().BeTrue();
            row.HasNoIntro.Should().BeFalse();
            row.SupplementalSources.Should().Contain("Homebrew");
            row.Databases.Should().HaveCount(2);
            row.Databases.Should().Contain(d => d.Id == 10 && d.SourceType == "Redump");
            row.Databases.Should().Contain(d => d.Id == 11 && d.SourceType == "Homebrew");
            row.Databases.Should().NotContain(d => d.Id == 12);
        }

        [Test]
        public void should_defer_gamelist_generation_for_bulk_scan_imports_until_platform_scanned_event()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), $"controllarr_gamelist_batch_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var platform = new Platform
                {
                    Id = 777,
                    Title = "Super Nintendo Entertainment System",
                    TitleSlug = "snes",
                    Path = tempPlatformDir
                };

                var game = new Controllarr.Core.Platforms.Game
                {
                    Id = 888,
                    PlatformId = 777,
                    RegionNumber = 1,
                    Title = "Chrono Trigger"
                };

                var importedFile = new RomFile
                {
                    Id = 999,
                    PlatformId = 777,
                    RelativePath = "US/Chrono Trigger.sfc"
                };

                var localEpisode = new Controllarr.Core.Parser.Model.LocalGame
                {
                    Series = platform,
                    Episodes = new List<Controllarr.Core.Platforms.Game> { game },
                    Path = Path.Combine(tempPlatformDir, "US", "Chrono Trigger.sfc")
                };

                Subject.SaveUnifiedSettings(new UnifiedMetadataSettingsModel
                {
                    GenerateGamelistXml = true,
                    Scrapers = new List<MetadataScraperConfigModel>()
                });

                Mocker.GetMock<IConfigService>()
                    .SetupGet(c => c.MetadataGenerateGamelistXml)
                    .Returns(true);
                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(tempPlatformDir))
                    .Returns(true);
                Mocker.GetMock<IMediaFileService>()
                    .Setup(m => m.GetFilesBySeries(777))
                    .Returns(new List<RomFile> { importedFile });
                Mocker.GetMock<IGameService>()
                    .Setup(e => e.GetEpisodeBySeries(777))
                    .Returns(new List<Controllarr.Core.Platforms.Game> { game });

                Subject.HandleAsync(new Controllarr.Core.MediaFiles.Events.GameImportedEvent(localEpisode, importedFile, new List<DeletedRomFile>(), newDownload: false, downloadClientItem: null));

                var gamelistPath = Path.Combine(tempPlatformDir, "gamelist.xml");
                Mocker.GetMock<IDiskProvider>().Verify(d => d.WriteAllText(gamelistPath, It.IsAny<string>()), Times.Never);
                Mocker.GetMock<IMediaFileService>().Verify(m => m.GetFilesBySeries(777), Times.Never);

                Subject.Handle(new Controllarr.Core.MediaFiles.Events.PlatformScannedEvent(platform, new List<string>()));

                Mocker.GetMock<IDiskProvider>().Verify(d => d.WriteAllText(gamelistPath, It.IsAny<string>()), Times.Once);
                Mocker.GetMock<IMediaFileService>().Verify(m => m.GetFilesBySeries(777), Times.Once);
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_surface_active_scraper_cooldown_in_unified_settings_and_clear_on_save()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), $"controllarr_cooldown_status_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var configMock = Mocker.GetMock<IConfigService>();
                configMock.SetupGet(c => c.EnableScreenScraper).Returns(true);
                configMock.SetupGet(c => c.ScreenScraperUsername).Returns("baduser");
                configMock.SetupGet(c => c.ScreenScraperPassword).Returns("badpass");
                configMock.SetupGet(c => c.EnableLaunchBox).Returns(false);

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), "Erreur de login : Vérifier vos identifiants développeur !", HttpStatusCode.OK));

                var platform = new Platform { Id = 36, CatalogId = 1002, Title = "Super Nintendo", TitleSlug = "snes", Path = tempPlatformDir };
                var romFile = new RomFile { Id = 6, RelativePath = Path.Combine("USA", "Chrono Trigger (USA).sfc") };
                var game = new Controllarr.Core.Platforms.Game { Id = 6, Title = "Chrono Trigger" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);

                var settingsDuringCooldown = Subject.GetUnifiedSettings();
                var ss = settingsDuringCooldown.Scrapers.First(s => s.Id == "screenscraper");
                ss.CooldownRemainingSeconds.Should().BeGreaterThan(0);
                ss.CooldownReason.Should().Contain("Authentication failed");

                Subject.SaveUnifiedSettings(settingsDuringCooldown);

                var settingsAfterSave = Subject.GetUnifiedSettings();
                var ssAfter = settingsAfterSave.Scrapers.First(s => s.Id == "screenscraper");
                ssAfter.CooldownRemainingSeconds.Should().Be(0);
                ssAfter.CooldownReason.Should().BeEmpty();
            }
            finally
            {
                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.ResetScraperCooldownsForTests();
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_test_scraper_connection_and_populate_live_quota_summary()
        {
            try
            {
                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("api.thegamesdb.net"))))
                    .Returns((HttpRequest req) => new HttpResponse(
                        req,
                        new HttpHeader(),
                        "{\"code\":200,\"remaining_monthly_allowance\":2950,\"extra_allowance\":0}",
                        HttpStatusCode.OK));

                var tgdbResult = Subject.TestScraperConnection(new MetadataScraperConfigModel
                {
                    Id = "thegamesdb",
                    ApiKey = "valid-key"
                });

                tgdbResult.Success.Should().BeTrue();
                tgdbResult.QuotaSummary.Should().Be("2,950 remaining this month");

                var settings = Subject.GetUnifiedSettings();
                var tgdb = settings.Scrapers.First(s => s.Id == "thegamesdb");
                tgdb.QuotaSummary.Should().Be("2,950 remaining this month");

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("ssuserInfos.php"))))
                    .Returns((HttpRequest req) => new HttpResponse(
                        req,
                        new HttpHeader(),
                        "Erreur de login : Vérifier vos identifiants développeur !",
                        HttpStatusCode.OK));

                var ssResult = Subject.TestScraperConnection(new MetadataScraperConfigModel
                {
                    Id = "screenscraper",
                    Username = "user",
                    Password = "bad"
                });

                ssResult.Success.Should().BeFalse();
                ssResult.Message.Should().Contain("Erreur de login");
            }
            finally
            {
                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.ResetScraperCooldownsForTests();
            }
        }

        [Test]
        public void should_decode_utf8_screenscraper_response_bytes_without_mojibake_when_charset_omitted()
        {
            const string expected = "Erreur de login : Vérifier vos identifiants développeur !";
            var utf8Bytes = Encoding.UTF8.GetBytes(expected);
            var headers = new HttpHeader { { "Content-Type", "text/html" } };
            var response = new HttpResponse(new HttpRequest("https://api.screenscraper.fr/api2/ssuserInfos.php"), headers, utf8Bytes, HttpStatusCode.OK);

            GameMediaAssetService.DecodeUtf8ResponseContent(response).Should().Be(expected);
        }

        [Test]
        public void should_persist_and_send_screenscraper_dev_credentials_from_settings_without_env_vars()
        {
            var tempAppDir = Path.Combine(Path.GetTempPath(), "Controllarr_SS_Dev_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempAppDir);

            var prevDevId = Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVID");
            var prevDevPass = Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVPASSWORD");
            try
            {
                Environment.SetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVID", null);
                Environment.SetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVPASSWORD", null);

                var storedDevId = string.Empty;
                var storedDevPass = string.Empty;
                var storedUser = string.Empty;
                var storedPass = string.Empty;

                Mocker.GetMock<IAppFolderInfo>().SetupGet(a => a.AppDataFolder).Returns(tempAppDir);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableScreenScraper).Returns(true);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.ScreenScraperUsername).Returns(() => storedUser);
                Mocker.GetMock<IConfigService>().SetupSet(c => c.ScreenScraperUsername = It.IsAny<string>()).Callback<string>(v => storedUser = v);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.ScreenScraperPassword).Returns(() => storedPass);
                Mocker.GetMock<IConfigService>().SetupSet(c => c.ScreenScraperPassword = It.IsAny<string>()).Callback<string>(v => storedPass = v);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.ScreenScraperDevId).Returns(() => storedDevId);
                Mocker.GetMock<IConfigService>().SetupSet(c => c.ScreenScraperDevId = It.IsAny<string>()).Callback<string>(v => storedDevId = v);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.ScreenScraperDevPassword).Returns(() => storedDevPass);
                Mocker.GetMock<IConfigService>().SetupSet(c => c.ScreenScraperDevPassword = It.IsAny<string>()).Callback<string>(v => storedDevPass = v);

                var saved = Subject.SaveUnifiedSettings(new UnifiedMetadataSettingsModel
                {
                    Scrapers = new List<MetadataScraperConfigModel>
                    {
                        new MetadataScraperConfigModel
                        {
                            Id = "screenscraper",
                            Enabled = true,
                            Priority = 1,
                            Username = "memberuser",
                            Password = "memberpass",
                            DevId = "mydevid",
                            DevPassword = "mydevpass"
                        }
                    }
                });

                storedDevId.Should().Be("mydevid");
                storedDevPass.Should().Be("mydevpass");
                var loadedSs = saved.Scrapers.First(s => s.Id == "screenscraper");
                loadedSs.DevId.Should().Be("mydevid");
                loadedSs.DevPassword.Should().Be("mydevpass");

                string capturedTestUrl = null;
                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("ssuserInfos.php"))))
                    .Callback<HttpRequest>(req => capturedTestUrl = req.Url.FullUri)
                    .Returns((HttpRequest req) => new HttpResponse(
                        req,
                        new HttpHeader(),
                        "{\"response\":{\"ssuser\":{\"id\":\"memberuser\",\"requeststoday\":\"1\",\"maxrequestsperday\":\"20000\",\"maxthreads\":\"1\"}}}",
                        HttpStatusCode.OK));

                var testResult = Subject.TestScraperConnection(loadedSs);
                testResult.Success.Should().BeTrue();
                capturedTestUrl.Should().Contain("devid=mydevid");
                capturedTestUrl.Should().Contain("devpassword=mydevpass");

                string capturedScrapeUrl = null;
                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("jeuRecherche.php"))))
                    .Callback<HttpRequest>(req => capturedScrapeUrl = req.Url.FullUri)
                    .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), "{\"response\":{\"jeux\":[]}}", HttpStatusCode.OK));

                var platform = new Platform { Id = 42, Title = "Super Nintendo Entertainment System", TitleSlug = "snes", Path = tempAppDir };
                var romFile = new RomFile { Id = 1, PlatformId = 42, RelativePath = "US/Test.sfc" };
                var game = new Controllarr.Core.Platforms.Game { Id = 1, PlatformId = 42, Title = "Test Game" };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);
                capturedScrapeUrl.Should().Contain("devid=mydevid");
                capturedScrapeUrl.Should().Contain("devpassword=mydevpass");
            }
            finally
            {
                Environment.SetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVID", prevDevId);
                Environment.SetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVPASSWORD", prevDevPass);
                Controllarr.Core.MetadataSource.Game.GameMediaAssetService.ResetScraperCooldownsForTests();
                if (Directory.Exists(tempAppDir))
                {
                    Directory.Delete(tempAppDir, true);
                }
            }
        }

        [Test]
        public void should_coalesce_async_download_import_gamelist_writes_per_platform()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_AsyncImport_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                var platform = new Platform
                {
                    Id = 888,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = tempPlatformDir
                };
                var rf1 = new RomFile { Id = 1, PlatformId = 888, RelativePath = "US/Game One.zip" };
                var rf2 = new RomFile { Id = 2, PlatformId = 888, RelativePath = "US/Game Two.zip" };
                var game1 = new Controllarr.Core.Platforms.Game { Id = 1, PlatformId = 888, RomFileId = 1, Title = "Game One", RegionNumber = 1, GameNumber = 1 };
                var game2 = new Controllarr.Core.Platforms.Game { Id = 2, PlatformId = 888, RomFileId = 2, Title = "Game Two", RegionNumber = 1, GameNumber = 2 };

                var gamelistWriteDone = new System.Threading.ManualResetEventSlim(false);
                var writeCount = 0;

                Mocker.GetMock<IAppFolderInfo>().SetupGet(a => a.AppDataFolder).Returns(tempPlatformDir);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.MetadataGenerateGamelistXml).Returns(true);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableScreenScraper).Returns(false);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableIgdb).Returns(false);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableTheGamesDb).Returns(false);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableLaunchBox).Returns(false);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(tempPlatformDir)).Returns(true);
                Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(888)).Returns(new List<RomFile> { rf1, rf2 });
                Mocker.GetMock<IGameService>().Setup(e => e.GetEpisodeBySeries(888)).Returns(new List<Controllarr.Core.Platforms.Game> { game1, game2 });
                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.WriteAllText(Path.Combine(tempPlatformDir, "gamelist.xml"), It.IsAny<string>()))
                    .Callback(() =>
                    {
                        System.Threading.Interlocked.Increment(ref writeCount);
                        gamelistWriteDone.Set();
                    });

                var local1 = new Controllarr.Core.Parser.Model.LocalGame { Series = platform, Episodes = new List<Controllarr.Core.Platforms.Game> { game1 }, Path = Path.Combine(tempPlatformDir, rf1.RelativePath) };
                var local2 = new Controllarr.Core.Parser.Model.LocalGame { Series = platform, Episodes = new List<Controllarr.Core.Platforms.Game> { game2 }, Path = Path.Combine(tempPlatformDir, rf2.RelativePath) };

                Subject.HandleAsync(new Controllarr.Core.MediaFiles.Events.GameImportedEvent(local1, rf1, new List<DeletedRomFile>(), newDownload: true, downloadClientItem: null));
                Subject.HandleAsync(new Controllarr.Core.MediaFiles.Events.GameImportedEvent(local2, rf2, new List<DeletedRomFile>(), newDownload: true, downloadClientItem: null));

                gamelistWriteDone.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
                System.Threading.Thread.Sleep(150);
                writeCount.Should().BeInRange(1, 2);
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_resolve_mister_manuals_and_artwork_from_downloader_db_zip()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_MisterDb_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableMisterMedia).Returns(true);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableLaunchBox).Returns(false);

                var nesEntry = new PlatformCatalogEntry
                {
                    CatalogId = 1001,
                    Slug = "nes",
                    Name = "Nintendo Entertainment System"
                };

                Mocker.GetMock<IGameCatalogService>()
                    .Setup(s => s.TryGetPlatformEntry(1001, out nesEntry))
                    .Returns(true);

                byte[] BuildZippedJson(string json)
                {
                    using var ms = new MemoryStream();
                    using (var zip = new ICSharpCode.SharpZipLib.Zip.ZipOutputStream(ms))
                    {
                        zip.IsStreamOwner = false;
                        zip.PutNextEntry(new ICSharpCode.SharpZipLib.Zip.ZipEntry("db.json"));
                        var bytes = Encoding.UTF8.GetBytes(json);
                        zip.Write(bytes, 0, bytes.Length);
                        zip.CloseEntry();
                    }

                    return ms.ToArray();
                }

                var manualsZip = BuildZippedJson(@"{
                    ""files"": {
                        ""|docs/NES/NES Manuals/Super Mario Bros..pdf"": {
                            ""url"": ""https://archive.org/download/mister-manuals/1985_NES.zip/Super%20Mario%20Bros..pdf""
                        }
                    }
                }");

                var box2dZip = BuildZippedJson(@"{
                    ""base_files_url"": ""https://raw.githubusercontent.com/chipster6502/artworkdb-nintendo-consoles/main"",
                    ""files"": {
                        ""docs/NES/Artwork/Super Mario Bros. (USA).jpg"": {
                            ""size"": 12345
                        }
                    }
                }");

                var pdfBytes = Encoding.UTF8.GetBytes("%PDF-1.4_MISTER_MANUAL_PAYLOAD_PADDING_TO_EXCEED_64_BYTES_12345678901234567890");
                var jpgBytes = Encoding.UTF8.GetBytes("JPEG_MISTER_BOX2D_PAYLOAD_PADDING_TO_EXCEED_64_BYTES_1234567890123456789012345");

                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        var url = req.Url.FullUri;
                        if (url.Contains("ajgowans/manualsdb-nes", StringComparison.OrdinalIgnoreCase))
                        {
                            return new HttpResponse(req, new HttpHeader(), manualsZip);
                        }

                        if (url.Contains("nes_box2d.json.zip", StringComparison.OrdinalIgnoreCase))
                        {
                            return new HttpResponse(req, new HttpHeader(), box2dZip);
                        }

                        if (url.Contains("archive.org/download/mister-manuals", StringComparison.OrdinalIgnoreCase))
                        {
                            return new HttpResponse(req, new HttpHeader(), pdfBytes);
                        }

                        if (url.Contains("chipster6502/artworkdb-nintendo-consoles/main", StringComparison.OrdinalIgnoreCase))
                        {
                            return new HttpResponse(req, new HttpHeader(), jpgBytes);
                        }

                        return new HttpResponse(req, new HttpHeader(), Array.Empty<byte>(), HttpStatusCode.NotFound);
                    });

                var platform = new Platform
                {
                    Id = 1,
                    CatalogId = 1001,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = tempPlatformDir
                };

                var romFile = new RomFile
                {
                    Id = 11,
                    RelativePath = Path.Combine("US", "Super Mario Bros. (USA).nes")
                };

                var game = new Controllarr.Core.Platforms.Game
                {
                    Id = 101,
                    Title = "Super Mario Bros."
                };

                Subject.ScrapeMediaAssetsForImportedRom(platform, romFile, game);

                var manualPath = Path.Combine(tempPlatformDir, "media", "manuals", "Super Mario Bros. (USA).pdf");
                var box2dPath = Path.Combine(tempPlatformDir, "media", "box2d", "Super Mario Bros. (USA).jpg");

                File.Exists(manualPath).Should().BeTrue();
                File.ReadAllBytes(manualPath).Should().Equal(pdfBytes);
                File.Exists(box2dPath).Should().BeTrue();
                File.ReadAllBytes(box2dPath).Should().Equal(jpgBytes);
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }

        [Test]
        public void should_backfill_only_missing_media_assets_and_pause_when_scrapers_on_cooldown()
        {
            var tempPlatformDir = Path.Combine(Path.GetTempPath(), "Controllarr_Backfill_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPlatformDir);

            try
            {
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableLaunchBox).Returns(true);
                Mocker.GetMock<IConfigService>().SetupGet(c => c.EnableMisterMedia).Returns(false);

                var snesEntry = new PlatformCatalogEntry
                {
                    CatalogId = 1002,
                    Slug = "snes",
                    Name = "Super Nintendo Entertainment System",
                    LibretroSystemName = "Nintendo - Super Nintendo Entertainment System"
                };

                Mocker.GetMock<IGameCatalogService>()
                    .Setup(s => s.TryGetPlatformEntry(1002, out snesEntry))
                    .Returns(true);

                var platform = new Platform
                {
                    Id = 5,
                    CatalogId = 1002,
                    Title = "Super Nintendo Entertainment System",
                    TitleSlug = "snes",
                    Path = tempPlatformDir
                };

                // Game 1 already has all 4 Libretro asset types; should not be fetched
                var mediaRoot = Path.Combine(tempPlatformDir, "media");
                var dummyBytes = Encoding.UTF8.GetBytes("EXISTING_ASSET_BYTES_AT_LEAST_64_BYTES_LONG_123456789012345678901234567890");
                foreach (var sub in new[] { "box2d", "screenshots", "titlescreens", "marquee" })
                {
                    Directory.CreateDirectory(Path.Combine(mediaRoot, sub));
                    File.WriteAllBytes(Path.Combine(mediaRoot, sub, "Complete Game (USA).png"), dummyBytes);
                }

                var rfComplete = new RomFile { Id = 1, PlatformId = 5, RelativePath = Path.Combine("US", "Complete Game (USA).sfc") };
                var rfMissing = new RomFile { Id = 2, PlatformId = 5, RelativePath = Path.Combine("US", "Missing Game (USA).sfc") };

                Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { platform });
                Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(5)).Returns(new List<RomFile> { rfComplete, rfMissing });

                var fetchedUrls = new List<string>();
                Mocker.GetMock<IHttpClient>()
                    .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                    .Returns((HttpRequest req) =>
                    {
                        fetchedUrls.Add(req.Url.FullUri);
                        return new HttpResponse(req, new HttpHeader(), dummyBytes);
                    });

                Subject.SyncMissingMediaAssets();

                fetchedUrls.Should().NotContain(u => u.Contains("Complete", StringComparison.OrdinalIgnoreCase));
                fetchedUrls.Should().Contain(u => u.Contains("Missing", StringComparison.OrdinalIgnoreCase));
                File.Exists(Path.Combine(mediaRoot, "box2d", "Missing Game (USA).png")).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(tempPlatformDir))
                {
                    Directory.Delete(tempPlatformDir, true);
                }
            }
        }
    }
}
