using System.Collections.Generic;
using Controllarr.Core.Games.RetroAchievements;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.GamesTests
{
    [TestFixture]
    public class RetroAchievementsServiceFixture
    {
        private RetroAchievementsService _subject;

        [SetUp]
        public void Setup()
        {
            _subject = new RetroAchievementsService();
        }

        [TestCase("RetroPlayer", "AbCdEfGh1234567890ZyXwVu", true)]
        [TestCase("", "AbCdEfGh1234567890ZyXwVu", false)]
        [TestCase("RetroPlayer", "shortkey", false)]
        public void should_validate_retroachievements_credentials(string username, string apiKey, bool expected)
        {
            _subject.ValidateCredentials(username, apiKey).Should().Be(expected);
        }

        [Test]
        public void should_calculate_mastery_progress_and_badge_showcase()
        {
            var badges = new List<RetroAchievementBadge>
            {
                new RetroAchievementBadge { Id = 1, Title = "First Boss", Points = 10, Unlocked = true, HardcoreUnlocked = true },
                new RetroAchievementBadge { Id = 2, Title = "All Secrets", Points = 25, Unlocked = true, HardcoreUnlocked = true }
            };

            var progress = _subject.CalculateMasteryProgress("RetroPlayer", "Super Metroid", "ABCD1234EF567890", badges);

            progress.TotalAchievements.Should().Be(2);
            progress.UnlockedAchievements.Should().Be(2);
            progress.HardcoreUnlockedAchievements.Should().Be(2);
            progress.MasteryPercentage.Should().Be(100m);
            progress.IsMastered.Should().BeTrue();
            progress.RomMd5Hash.Should().Be("abcd1234ef567890");
        }

        [TestCase("SNES / Super Famicom", "SNES", true)]
        [TestCase("SNES / Super Famicom", "Super Nintendo Entertainment System", true)]
        [TestCase("SNES / Super Famicom", "NES", false)]
        [TestCase("SNES / Super Famicom", "Nintendo Entertainment System", false)]
        [TestCase("NES / Famicom", "Nintendo Entertainment System", true)]
        [TestCase("NES / Famicom", "nes", true)]
        [TestCase("PlayStation", "PlayStation 2", false)]
        [TestCase("PlayStation", "PS1", true)]
        public void should_differentiate_consoles_accurately(string raConsole, string targetConsole, bool expectedMatch)
        {
            RetroAchievementsService.MatchesConsole(raConsole, targetConsole).Should().Be(expectedMatch);
        }

        [TestCase("nes", 7)]
        [TestCase("Nintendo Entertainment System", 7)]
        [TestCase("snes", 3)]
        [TestCase("Super Nintendo Entertainment System", 3)]
        [TestCase("genesis", 1)]
        [TestCase("Sega Genesis / Mega Drive", 1)]
        [TestCase("gb", 4)]
        [TestCase("gba", 5)]
        [TestCase("gbc", 6)]
        [TestCase("n64", 2)]
        [TestCase("ps1", 12)]
        [TestCase("sg1000", 33)]
        [TestCase("neogeocd", 56)]
        [TestCase("supervision", 63)]
        [TestCase("arduboy", 71)]
        [TestCase("arcadia2001", 73)]
        [TestCase("vc4000", 74)]
        [TestCase("supergrafx", 8)]
        [TestCase("ws", 38)]
        [TestCase("ngp", 14)]
        [TestCase("videopacplus", 23)]
        public void should_resolve_console_id_accurately(string console, int expectedId)
        {
            RetroAchievementsService.ResolveConsoleId(console).Should().Be(expectedId);
        }

        [TestCase("The Adventures of Bayou Billy", "adventuresofbayoubilly")]
        [TestCase("Adventures of Bayou Billy, The", "adventuresofbayoubilly")]
        [TestCase("Adventures of Bayou Billy, The (USA)", "adventuresofbayoubilly")]
        [TestCase("The Legend of Zelda", "legendofzelda")]
        [TestCase("Legend of Zelda, The", "legendofzelda")]
        public void should_normalize_game_titles_identically_with_leading_or_trailing_articles(string rawTitle, string expectedNorm)
        {
            RetroAchievementsService.NormalizeGameTitle(rawTitle).Should().Be(expectedNorm);
        }

        [Test]
        public void should_capture_all_verified_md5_hashes_and_sync_to_dat_cache()
        {
            var tempAppDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ra_test_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempAppDir);

            try
            {
                var appFolderMock = new Moq.Mock<Controllarr.Common.EnvironmentInfo.IAppFolderInfo>();
                appFolderMock.Setup(a => a.AppDataFolder).Returns(tempAppDir);

                var httpMock = new Moq.Mock<Controllarr.Common.Http.IHttpClient>();
                const string apiPayload = @"[
  {
    ""ID"": 101,
    ""Title"": ""Super Mario World ~Hack~"",
    ""NumAchievements"": 24,
    ""ConsoleName"": ""SNES / Super Famicom"",
    ""Hashes"": [""aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"", ""BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB"", ""aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa""]
  },
  {
    ""ID"": 102,
    ""Title"": ""No Achievements Entry"",
    ""NumAchievements"": 0,
    ""ConsoleName"": ""SNES / Super Famicom"",
    ""Hashes"": [""cccccccccccccccccccccccccccccccc""]
  }
]";

                httpMock.Setup(h => h.Get(Moq.It.IsAny<Controllarr.Common.Http.HttpRequest>()))
                        .Returns((Controllarr.Common.Http.HttpRequest req) =>
                            new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), apiPayload));

                var datCacheMock = new Moq.Mock<Controllarr.Core.Dat.IDatCacheService>();
                Controllarr.Core.Dat.DatFile insertedFile = null;
                List<Controllarr.Core.Dat.DatEntry> insertedEntries = null;
                datCacheMock.Setup(c => c.Insert(Moq.It.IsAny<Controllarr.Core.Dat.DatFile>(), Moq.It.IsAny<List<Controllarr.Core.Dat.DatEntry>>()))
                            .Callback<Controllarr.Core.Dat.DatFile, List<Controllarr.Core.Dat.DatEntry>>((f, e) =>
                            {
                                insertedFile = f;
                                insertedEntries = e;
                            })
                            .Returns((Controllarr.Core.Dat.DatFile f, List<Controllarr.Core.Dat.DatEntry> _) => f);

                var service = new RetroAchievementsService(httpMock.Object, appFolderMock.Object, null, datCacheMock.Object);

                // Without saved credentials, returns 0 cleanly
                service.SyncPlatformVerifiedHashesToDatCache("snes", "Super Nintendo Entertainment System").Should().Be(0);

                // Save credentials and sync
                service.ValidateCredentials("RetroPlayer", "AbCdEfGh1234567890ZyXwVu").Should().BeTrue();
                var count = service.SyncPlatformVerifiedHashesToDatCache("snes", "Super Nintendo Entertainment System");

                count.Should().Be(2);
                insertedFile.Should().NotBeNull();
                insertedFile.Category.Should().Be("RetroAchievements");
                insertedEntries.Should().HaveCount(2);
                insertedEntries[0].Md5.Should().Be("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
                insertedEntries[1].Md5.Should().Be("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
                insertedEntries[0].Region.Should().Be("RetroAchievements");

                // When the DAT entry is already fresh (<24h), skip re-inserting to avoid redundant refresh loops
                datCacheMock.Setup(c => c.GetAllDatFiles()).Returns(new List<Controllarr.Core.Dat.DatFile> { insertedFile });
                datCacheMock.Invocations.Clear();

                service.SyncPlatformVerifiedHashesToDatCache("snes", "Super Nintendo Entertainment System").Should().Be(0);
                datCacheMock.Verify(c => c.Insert(Moq.It.IsAny<Controllarr.Core.Dat.DatFile>(), Moq.It.IsAny<List<Controllarr.Core.Dat.DatEntry>>()), Moq.Times.Never());
            }
            finally
            {
                if (System.IO.Directory.Exists(tempAppDir))
                {
                    System.IO.Directory.Delete(tempAppDir, true);
                }
            }
        }
    }
}
