using System.Collections.Generic;
using System.Linq;
using System.Text;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.Dat.Events;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Languages;
using Controllarr.Core.Localization;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Notifications;
using Controllarr.Core.Notifications.Discord;
using Controllarr.Core.Notifications.Discord.Payloads;
using Controllarr.Core.Notifications.Mailgun;
using Controllarr.Core.Notifications.Pushover;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;

namespace Controllarr.Core.Test.NotificationTests
{
    [TestFixture]
    public class NotificationServiceFixture : CoreTest<NotificationService>
    {
        private Platform _platform;
        private Game _game;

        [SetUp]
        public void Setup()
        {
            _platform = new Platform
            {
                Id = 1,
                Title = "Super Nintendo Entertainment System",
                Path = @"C:\Roms\SNES",
                Ratings = new Ratings { Value = 9.0m },
                Genres = new List<string> { "Platformer" },
                Tags = new HashSet<int>()
            };

            _game = new Game
            {
                Id = 10,
                PlatformId = 1,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Super Mario World",
                Overview = "Classic platformer"
            };
        }

        [Test]
        public void should_format_grab_import_delete_and_collection_notifications_with_gaming_vocabulary()
        {
            var notification = new Mock<INotification>();
            var definition = new NotificationDefinition
            {
                Id = 1,
                Name = "TestNotification",
                OnGrab = true,
                OnDownload = true,
                OnImportComplete = true,
                OnEpisodeFileDelete = true,
                OnManualInteractionRequired = true,
                Tags = new HashSet<int>()
            };
            notification.SetupGet(n => n.Definition).Returns(definition);

            var providers = new List<INotification> { notification.Object };
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnGrabEnabled(true)).Returns(providers);
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnDownloadEnabled(true)).Returns(providers);
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnImportCompleteEnabled(true)).Returns(providers);
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnEpisodeFileDeleteEnabled(true)).Returns(providers);
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnManualInteractionEnabled(true)).Returns(providers);

            GrabMessage capturedGrab = null;
            DownloadMessage capturedDownload = null;
            ImportCompleteMessage capturedImportComplete = null;
            GameDeleteMessage capturedDelete = null;
            ManualInteractionRequiredMessage capturedManual = null;

            notification.Setup(n => n.OnGrab(It.IsAny<GrabMessage>())).Callback<GrabMessage>(m => capturedGrab = m);
            notification.Setup(n => n.OnDownload(It.IsAny<DownloadMessage>())).Callback<DownloadMessage>(m => capturedDownload = m);
            notification.Setup(n => n.OnImportComplete(It.IsAny<ImportCompleteMessage>())).Callback<ImportCompleteMessage>(m => capturedImportComplete = m);
            notification.Setup(n => n.OnEpisodeFileDelete(It.IsAny<GameDeleteMessage>())).Callback<GameDeleteMessage>(m => capturedDelete = m);
            notification.Setup(n => n.OnManualInteractionRequired(It.IsAny<ManualInteractionRequiredMessage>())).Callback<ManualInteractionRequiredMessage>(m => capturedManual = m);

            var quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 2));
            var remoteGame = new RemoteGame
            {
                Series = _platform,
                Episodes = new List<Game> { _game },
                ParsedGameInfo = new ParsedGameInfo { Quality = quality, ReleaseGroup = "No-Intro" },
                Release = new ReleaseInfo { Title = "Super Mario World (USA)" }
            };

            Subject.Handle(new GameGrabbedEvent(remoteGame));

            var romFile = new RomFile
            {
                Id = 100,
                Platform = _platform,
                Games = new List<Game> { _game },
                RegionNumber = 1,
                RelativePath = "USA/Super Mario World (USA).sfc",
                Quality = quality
            };
            var localGame = new LocalGame
            {
                Series = _platform,
                Episodes = new List<Game> { _game },
                Quality = quality,
                Path = @"C:\Downloads\Super Mario World (USA).sfc"
            };

            Subject.Handle(new GameImportedEvent(localGame, romFile, new List<DeletedRomFile>(), true, null));

            var fullRegionRemote = new RemoteGame
            {
                Series = _platform,
                Episodes = new List<Game> { _game },
                ParsedGameInfo = new ParsedGameInfo { Quality = quality, FullSeason = true }
            };
            var trackedDownload = new TrackedDownload
            {
                RemoteGame = fullRegionRemote,
                DownloadItem = new DownloadClientItem
                {
                    DownloadId = "dl-1",
                    Title = "SNES USA Set",
                    OutputPath = new Controllarr.Common.Disk.OsPath(@"C:\Downloads\SNES_USA")
                }
            };

            Subject.Handle(new DownloadCompletedEvent(trackedDownload, _platform.Id, new List<RomFile> { romFile }, null));
            Subject.Handle(new RomFileDeletedEvent(romFile, DeleteMediaFileReason.Manual));
            Subject.Handle(new ManualInteractionRequiredEvent(trackedDownload, null));

            var singleExpected = "Super Nintendo Entertainment System (US) - Super Mario World [NoIntroVerified Rev 2]";
            var collectionExpected = "Super Nintendo Entertainment System - US Collection [NoIntroVerified Rev 2]";

            capturedGrab.Message.Should().Be(singleExpected);
            capturedDownload.Message.Should().Be(singleExpected);
            capturedDelete.Message.Should().Be(singleExpected);
            capturedManual.Message.Should().Be(singleExpected);
            capturedImportComplete.Message.Should().Be(collectionExpected);

            foreach (var msg in new[] { capturedGrab.Message, capturedDownload.Message, capturedImportComplete.Message, capturedDelete.Message, capturedManual.Message })
            {
                msg.Should().NotContain("Region");
                msg.Should().NotContain("1x01");
                msg.Should().NotContain("Game");
                msg.Should().NotContain("Proper");
                msg.Should().NotContain("Sonarr");
            }
        }

        [Test]
        public void pushover_should_use_controllarr_branding_and_gaming_titles()
        {
            var httpClient = Mocker.GetMock<IHttpClient>();
            HttpRequest capturedTestRequest = null;
            httpClient.Setup(c => c.Post(It.IsAny<HttpRequest>()))
                      .Callback<HttpRequest>(r => capturedTestRequest = r)
                      .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), string.Empty));

            var pushoverProxy = new PushoverProxy(httpClient.Object, Mocker.GetMock<ILocalizationService>().Object, LogManager.GetCurrentClassLogger());
            var settings = new PushoverSettings { ApiKey = "app-token", UserKey = "user-key" };

            var failure = pushoverProxy.Test(settings);
            failure.Should().BeNull();
            var formBody = Encoding.UTF8.GetString(capturedTestRequest.ContentData);
            formBody.Should().Contain("Controllarr%20-%20Test%20Notification");
            formBody.Should().Contain("This%20is%20a%20test%20message%20from%20Controllarr");
            formBody.Should().NotContain("Sonarr");

            var proxyMock = new Mock<IPushoverProxy>();
            var pushover = new Pushover(proxyMock.Object)
            {
                Definition = new NotificationDefinition { Settings = settings }
            };

            pushover.OnGrab(new GrabMessage { Message = "SNES (USA) - Super Mario World" });
            pushover.OnDownload(new DownloadMessage { Message = "SNES (USA) - Super Mario World" });

            proxyMock.Verify(p => p.SendNotification("Controllarr - Game Grabbed", "SNES (USA) - Super Mario World", settings), Times.Once());
            proxyMock.Verify(p => p.SendNotification("Controllarr - Game Downloaded", "SNES (USA) - Super Mario World", settings), Times.Once());
        }

        [Test]
        public void mailgun_should_use_controllarr_test_message()
        {
            var mailgunProxy = Mocker.GetMock<IMailgunProxy>();
            var settings = new MailgunSettings { ApiKey = "key", From = "from@example.com", SenderDomain = "example.com" };
            var mailgun = new MailGun(mailgunProxy.Object, Mocker.GetMock<ILocalizationService>().Object, LogManager.GetCurrentClassLogger())
            {
                Definition = new NotificationDefinition { Settings = settings }
            };

            var result = mailgun.Test();

            result.IsValid.Should().BeTrue();
            mailgunProxy.Verify(p => p.SendNotification("Controllarr - Test Notification", "This is a test message from Controllarr, through Mailgun.", settings), Times.Once());
        }

        [Test]
        public void discord_should_use_controllarr_icon_gaming_descriptions_and_omit_tv_fields()
        {
            var discordProxy = Mocker.GetMock<IDiscordProxy>();
            var configFileProvider = Mocker.GetMock<IConfigFileProvider>();
            configFileProvider.SetupGet(c => c.InstanceName).Returns("Controllarr");

            DiscordPayload grabPayload = null;
            DiscordPayload importPayload = null;
            discordProxy.Setup(p => p.SendPayload(It.IsAny<DiscordPayload>(), It.IsAny<DiscordSettings>()))
                        .Callback<DiscordPayload, DiscordSettings>((p, _) =>
                        {
                            if (p.Embeds?.FirstOrDefault()?.Description == "Game Grabbed")
                            {
                                grabPayload = p;
                            }
                            else
                            {
                                importPayload = p;
                            }
                        });

            var settings = new DiscordSettings();
            var discord = new Discord(discordProxy.Object, configFileProvider.Object, Mocker.GetMock<ILocalizationService>().Object)
            {
                Definition = new NotificationDefinition { Settings = settings }
            };

            discord.OnGrab(new GrabMessage
            {
                Series = _platform,
                Quality = new QualityModel(Quality.NoIntroVerified),
                Episode = new RemoteGame
                {
                    Series = _platform,
                    Episodes = new List<Game> { _game },
                    ParsedGameInfo = new ParsedGameInfo { ReleaseGroup = "No-Intro" },
                    Release = new ReleaseInfo { Title = "Super Mario World (USA)", Size = 524288, Indexer = "Archive" }
                }
            });

            var romFile = new RomFile
            {
                Platform = _platform,
                Games = new List<Game> { _game },
                Quality = new QualityModel(Quality.NoIntroVerified),
                Size = 524288,
                Languages = new List<Language> { Language.English },
                SceneName = "Super Mario World (USA)"
            };

            discord.OnDownload(new DownloadMessage
            {
                Series = _platform,
                RomFile = romFile,
                EpisodeInfo = new LocalGame(),
                OldFiles = new List<DeletedRomFile>()
            });

            grabPayload.Should().NotBeNull();
            var grabEmbed = grabPayload.Embeds.Single();
            grabEmbed.Description.Should().Be("Game Grabbed");
            grabEmbed.Title.Should().Be("Super Nintendo Entertainment System (US) - Super Mario World");
            grabEmbed.Author.IconUrl.Should().Be("https://raw.githubusercontent.com/12thirtyfour/Controllarr/main/Logo/256.png");
            grabEmbed.Fields.First(f => f.Name == "Links").Value.Should().NotContain("IMDB");

            importPayload.Should().NotBeNull();
            var importEmbed = importPayload.Embeds.Single();
            importEmbed.Description.Should().Be("Game Imported");
            importEmbed.Title.Should().Be("Super Nintendo Entertainment System (US) - Super Mario World");
            importEmbed.Author.IconUrl.Should().Be("https://raw.githubusercontent.com/12thirtyfour/Controllarr/main/Logo/256.png");
            importEmbed.Fields.Select(f => f.Name).Should().NotContain("Codecs");
            importEmbed.Fields.Select(f => f.Name).Should().NotContain("Subtitles");
        }

        [Test]
        public void download_completed_should_ignore_null_episode_files()
        {
            var notification = Mocker.GetMock<INotification>();
            ImportCompleteMessage capturedImportComplete = null;
            notification.Setup(n => n.Definition).Returns(new NotificationDefinition { Id = 1, Name = "TestNotifier", OnImportComplete = true });
            notification.Setup(n => n.OnImportComplete(It.IsAny<ImportCompleteMessage>())).Callback<ImportCompleteMessage>(m => capturedImportComplete = m);
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnImportCompleteEnabled()).Returns(new List<INotification> { notification.Object });

            var romFile = new RomFile
            {
                Id = 10,
                Platform = _platform,
                RegionNumber = 1,
                RelativePath = "USA/Super Mario World (USA).sfc",
                Quality = new QualityModel(Quality.NoIntroVerified)
            };

            var trackedDownload = new TrackedDownload
            {
                RemoteGame = new RemoteGame
                {
                    Series = _platform,
                    Episodes = new List<Game> { _game },
                    ParsedGameInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.NoIntroVerified), FullSeason = false }
                },
                DownloadItem = new DownloadClientItem
                {
                    DownloadId = "dl-null-file",
                    Title = "SNES Import",
                    OutputPath = new Controllarr.Common.Disk.OsPath(@"C:\Downloads\SNES")
                }
            };

            Subject.Handle(new DownloadCompletedEvent(trackedDownload, _platform.Id, new List<RomFile> { null, romFile }, null));

            capturedImportComplete.Should().NotBeNull();
            capturedImportComplete.RomFiles.Should().ContainSingle().Which.Should().BeSameAs(romFile);
            capturedImportComplete.DestinationPath.Should().NotBeNullOrWhiteSpace();
        }

        [Test]
        public void download_completed_should_not_notify_when_no_rom_files_were_imported()
        {
            var notification = Mocker.GetMock<INotification>();
            notification.Setup(n => n.Definition).Returns(new NotificationDefinition { Id = 1, Name = "TestNotifier", OnImportComplete = true });
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnImportCompleteEnabled()).Returns(new List<INotification> { notification.Object });

            var trackedDownload = new TrackedDownload
            {
                RemoteGame = new RemoteGame
                {
                    Series = _platform,
                    Episodes = new List<Game> { _game },
                    ParsedGameInfo = null
                },
                DownloadItem = new DownloadClientItem
                {
                    DownloadId = "dl-duplicate-only",
                    Title = "Duplicate Import",
                    OutputPath = new Controllarr.Common.Disk.OsPath(@"C:\Downloads\Duplicate")
                }
            };

            Subject.Handle(new DownloadCompletedEvent(trackedDownload, _platform.Id, new List<RomFile> { null }, null));

            notification.Verify(n => n.OnImportComplete(It.IsAny<ImportCompleteMessage>()), Times.Never());
        }

        [Test]
        public void download_completed_should_deduplicate_repeated_game_titles_across_variants()
        {
            var notification = Mocker.GetMock<INotification>();
            ImportCompleteMessage capturedImportComplete = null;
            notification.Setup(n => n.Definition).Returns(new NotificationDefinition { Id = 1, Name = "TestNotifier", OnImportComplete = true });
            notification.Setup(n => n.OnImportComplete(It.IsAny<ImportCompleteMessage>())).Callback<ImportCompleteMessage>(m => capturedImportComplete = m);
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnImportCompleteEnabled()).Returns(new List<INotification> { notification.Object });

            var proto1 = new Game { Id = 11, PlatformId = 1, RegionNumber = 1, Title = "F-Zero - GP Legend", FinaleType = "Proto 1" };
            var proto2 = new Game { Id = 12, PlatformId = 1, RegionNumber = 1, Title = "F-Zero - GP Legend", FinaleType = "Proto 2" };
            var romFile = new RomFile
            {
                Id = 200,
                Platform = _platform,
                Games = new List<Game> { proto1, proto2 },
                RegionNumber = 1,
                RelativePath = "US/F-Zero - GP Legend.zip",
                Quality = new QualityModel(Quality.NoIntroVerified)
            };

            var trackedDownload = new TrackedDownload
            {
                RemoteGame = new RemoteGame
                {
                    Series = _platform,
                    Episodes = new List<Game> { proto1, proto2 },
                    ParsedGameInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.NoIntroVerified) }
                },
                DownloadItem = new DownloadClientItem
                {
                    DownloadId = "dl-fzero",
                    Title = "F-Zero: GP Legend - Game Boy Advance",
                    OutputPath = new Controllarr.Common.Disk.OsPath(@"C:\Downloads\FZero")
                }
            };

            Subject.Handle(new DownloadCompletedEvent(trackedDownload, _platform.Id, new List<RomFile> { romFile }, null));

            capturedImportComplete.Should().NotBeNull();
            capturedImportComplete.Message.Should().Be($"Super Nintendo Entertainment System (US) - F-Zero - GP Legend [{Quality.NoIntroVerified.Name}]");
        }

        [Test]
        public void should_notify_on_dat_catalog_update_when_enabled()
        {
            var notification = Mocker.GetMock<INotification>();
            DatCatalogUpdateMessage capturedMessage = null;
            notification.Setup(n => n.Definition).Returns(new NotificationDefinition { Id = 2, Name = "DatNotifier", OnDatCatalogUpdate = true });
            notification.Setup(n => n.OnDatCatalogUpdate(It.IsAny<DatCatalogUpdateMessage>())).Callback<DatCatalogUpdateMessage>(m => capturedMessage = m);
            Mocker.GetMock<INotificationFactory>().Setup(f => f.OnDatCatalogUpdateEnabled(true)).Returns(new List<INotification> { notification.Object });

            var datFile = new DatFile { Id = 5, Name = "Nintendo - Super Nintendo Entertainment System" };

            Subject.Handle(new DatDatabaseUpdatedEvent(datFile, 3450));

            capturedMessage.Should().NotBeNull();
            capturedMessage.DatName.Should().Be("Nintendo - Super Nintendo Entertainment System");
            capturedMessage.EntryCount.Should().Be(3450);
            capturedMessage.Message.Should().Contain("Nintendo - Super Nintendo Entertainment System");
        }

        [Test]
        public void notification_definition_enable_should_include_rom_triggers()
        {
            new NotificationDefinition().Enable.Should().BeFalse();
            new NotificationDefinition { OnHashVerificationFailure = true }.Enable.Should().BeTrue();
            new NotificationDefinition { OnDatCatalogUpdate = true }.Enable.Should().BeTrue();
            new NotificationDefinition { OnDiscCompressionComplete = true }.Enable.Should().BeTrue();
        }
    }
}
