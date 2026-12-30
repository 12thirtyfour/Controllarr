using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.History;
using Controllarr.Core.Indexers;
using Controllarr.Core.Indexers.InternetArchive;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Patching;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.Patching
{
    [TestFixture]
    public class RomHackAutomationServiceFixture : CoreTest<RomHackAutomationService>
    {
        [SetUp]
        [TearDown]
        public void ResetGitHubRateLimit()
        {
            RomHackAutomationService.ResetGitHubRateLimitForTests();
        }

        [Test]
        public void should_search_community_sources_and_parse_results()
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.StartsWith("https://romhackplaza.org/?s="))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<a href=\"https://romhackplaza.org/hacks/super-mario-world-return\">Super Mario World Return</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://romhackplaza.org/hacks/super-mario-world-return")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<div>Base ROM: Super Mario World (USA)</div><div>CRC32: b19ed489</div><a href=\"https://romhackplaza.org/files/smw-return.bps\">Download BPS</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("archive.org/advancedsearch.php"))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"response\":{\"docs\":[{\"identifier\":\"smw-hack-pack\",\"title\":\"SMW Hack Pack\"}]}}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://archive.org/metadata/smw-hack-pack")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"files\":[{\"name\":\"patches/Super Mario World Return.ips\",\"size\":\"4096\"},{\"name\":\"patches/Super Mario World Return.bps\",\"size\":\"2048\"}]}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("api.github.com/search/repositories"))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"items\":[{\"full_name\":\"dev/snes-homebrew\",\"html_url\":\"https://github.com/dev/snes-homebrew\"}]}",
                    HttpStatusCode.OK));

            var results = Subject.SearchCommunitySources("Super Mario World", "snes");

            results.Should().Contain(r =>
                r.SourceName == "Romhack Plaza" &&
                r.Title == "Super Mario World Return" &&
                r.PatchFormat == "BPS" &&
                r.HasDirectDownload &&
                r.DownloadUrl == "https://romhackplaza.org/files/smw-return.bps" &&
                r.BaseGameTitle == "Super Mario World (USA)" &&
                r.BaseRomCrc32 == "b19ed489");

            results.Should().Contain(r =>
                r.SourceName.Contains("Internet Archive") &&
                r.PatchFormat == "BPS" &&
                r.HasDirectDownload &&
                r.DownloadUrl == "https://archive.org/download/smw-hack-pack/patches/Super%20Mario%20World%20Return.bps");

            results.Should().Contain(r => r.SourceName == "GitHub Homebrew" && r.IsHomebrew);
        }

        [Test]
        public void should_search_romhacking_net_archive_and_attribute_source()
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("archive.org/advancedsearch.php") && r.Url.FullUri.Contains("rhdn"))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"response\":{\"docs\":[{\"identifier\":\"romhacking.net-translations\",\"title\":\"ROMHacking.net Translations Pack\"}]}}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://archive.org/metadata/romhacking.net-translations")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"files\":[{\"name\":\"Mother 3 English Translation.bps\",\"size\":\"8192\"}]}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://archive.org/metadata/romhacking.net-homebrew-dump")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"files\":[{\"name\":\"Mother 3 Homebrew Demo.zip\",\"size\":\"4096\"}]}",
                    HttpStatusCode.OK));

            var results = Subject.SearchCommunitySources("Mother 3", "gba", includeHomebrew: true);

            results.Should().Contain(r =>
                r.SourceName == "ROMhacking.net (Archive)" &&
                r.PatchFormat == "BPS" &&
                r.HasDirectDownload &&
                r.DownloadUrl == "https://archive.org/download/romhacking.net-translations/Mother%203%20English%20Translation.bps" &&
                !r.IsHomebrew);

            results.Should().Contain(r =>
                r.SourceName == "ROMhacking.net (Archive)" &&
                r.IsHomebrew &&
                r.HasDirectDownload &&
                r.DownloadUrl == "https://archive.org/download/romhacking.net-homebrew-dump/Mother%203%20Homebrew%20Demo.zip");
        }

        [Test]
        public void should_reject_oversized_and_cross_platform_archive_patch_candidates()
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("archive.org/advancedsearch.php"))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"response\":{\"docs\":[{\"identifier\":\"spongebob-movie-game-mods-2018-2022\",\"title\":\"SpongeBob Movie Game Mods\"},{\"identifier\":\"atari2600-spongebob-patch\",\"title\":\"Atari 2600 SpongeBob Patch\"}]}}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://archive.org/metadata/spongebob-movie-game-mods-2018-2022")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"files\":[{\"name\":\"SpongeBob Movie Mods (GameCube)/Full Game Mods/EyePie - Movie Mashup.zip\",\"size\":\"1048576\"},{\"name\":\"Huge Mod Pack.zip\",\"size\":\"209715200\"}]}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://archive.org/metadata/atari2600-spongebob-patch")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"files\":[{\"name\":\"SpongeBob PixelPants.ips\",\"size\":\"4096\"}]}",
                    HttpStatusCode.OK));

            var results = Subject.SearchCommunitySources("SpongeBob", "atari2600", includeHomebrew: false);

            results.Should().NotContain(r => r.DownloadUrl.Contains("GameCube"));
            results.Should().NotContain(r => r.DownloadUrl.Contains("Huge%20Mod%20Pack"));
            results.Should().Contain(r =>
                r.PatchFormat == "IPS" &&
                r.DownloadUrl == "https://archive.org/download/atari2600-spongebob-patch/SpongeBob%20PixelPants.ips");
        }

        [Test]
        public void should_guard_non_bps_auto_patch_title_precision()
        {
            RomHackAutomationService.IsSafeAutoPatchTitleMatch(
                "Super Baseball",
                "HAP_Super_Baseball_Simulator_1.000_Unrestricted_Batting_Stances_v1.0",
                "ZIP",
                null).Should().BeFalse();

            RomHackAutomationService.IsSafeAutoPatchTitleMatch(
                "Super Mario World",
                "Super Mario World Return",
                "IPS",
                null).Should().BeTrue();

            RomHackAutomationService.IsSafeAutoPatchTitleMatch(
                "Super Baseball",
                "HAP_Super_Baseball_Simulator_1.000_Unrestricted_Batting_Stances_v1.0",
                "BPS",
                null).Should().BeTrue();
        }

        [Test]
        public void should_pause_github_queries_after_rate_limit_403()
        {
            var githubCalls = 0;
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("api.github.com"))))
                .Callback(() => githubCalls++)
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"message\":\"API rate limit exceeded\"}",
                    HttpStatusCode.Forbidden));

            Subject.SearchCommunitySources("Ms Pac-Man", "atari7800", includeHomebrew: true);
            var callsAfterFirstSearch = githubCalls;

            Subject.SearchCommunitySources("Donkey Kong", "atari2600", includeHomebrew: true);

            callsAfterFirstSearch.Should().Be(1);
            githubCalls.Should().Be(1);
        }

        [Test]
        public void should_attach_github_bearer_token_when_configured()
        {
            Mocker.GetMock<IConfigService>()
                .SetupGet(c => c.GitHubToken)
                .Returns("ghp_test_token_123");

            string capturedAuth = null;
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("api.github.com"))))
                .Callback<HttpRequest>(r => capturedAuth = r.Headers.GetSingleValue("Authorization"))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"items\":[]}",
                    HttpStatusCode.OK));

            Subject.SearchCommunitySources("Super Mario World", "snes", includeHomebrew: true);

            capturedAuth.Should().Be("Bearer ghp_test_token_123");
        }

        [Test]
        public void should_reject_sequel_mismatch_for_bps_and_ips_patches()
        {
            RomHackAutomationService.IsSafeAutoPatchTitleMatch(
                "Boktai 3",
                "Boktai - The Sun is in Your Hand (E) Undub v1.1",
                "BPS",
                null).Should().BeFalse();

            RomHackAutomationService.IsSafeAutoPatchTitleMatch(
                "Boktai 2",
                "Boktai 2 - Solar Boy Django (E) Undub v1.1",
                "BPS",
                null).Should().BeTrue();

            RomHackAutomationService.IsSafeAutoPatchTitleMatch(
                "Boktai",
                "Boktai - The Sun is in Your Hand (E) Undub v1.1",
                "BPS",
                null).Should().BeTrue();
        }

        [Test]
        public void should_reject_html_webpage_when_acquiring_patch()
        {
            var series = new Platform { Id = 1, Title = "Game Boy Advance", TitleSlug = "gba" };
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(1))
                .Returns(series);

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.DownloadFile(It.IsAny<string>(), It.IsAny<string>()))
                .Callback<string, string>((_, path) =>
                {
                    File.WriteAllText(path, "<!DOCTYPE html><html><body>Not a patch</body></html>");
                });

            var result = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 1,
                Title = "Pokemon Orange Islands",
                DownloadUrl = "https://example.com/page.html",
                SearchMissingBaseRom = false
            });

            result.Success.Should().BeFalse();
            result.BaseRomMissing.Should().BeFalse();
            result.Message.Should().Contain("HTML webpage");
            Mocker.GetMock<IRomPatchingService>()
                .Verify(p => p.ApplyPatchToLibrary(It.IsAny<RomPatchRequestModel>()), Times.Never);
        }

        [Test]
        public void should_flag_missing_base_rom_when_patch_cannot_find_retail_base()
        {
            var series = new Platform { Id = 1, Title = "Super Nintendo", TitleSlug = "snes" };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(1))
                .Returns(series);

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(1))
                .Returns(new List<Game>
                {
                    new Game { Id = 10, RegionNumber = 1, Title = "Super Mario World (USA)", RomFileId = 0 }
                });

            Mocker.GetMock<IRomPatchingService>()
                .Setup(p => p.TryApplyPatchFileForSeries(It.IsAny<string>(), series))
                .Returns(new RomPatchResultModel
                {
                    Success = false,
                    BaseRomMissing = true,
                    Message = "Base retail ROM not found in library."
                });

            var result = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 1,
                Title = "SMW Translation",
                BaseGameTitle = "Super Mario World",
                DownloadUrl = "https://example.com/smw.bps"
            });

            result.Success.Should().BeFalse();
            result.BaseRomMissing.Should().BeTrue();
            result.BaseRomSearchQueued.Should().BeTrue();
            Mocker.GetMock<IManageCommandQueue>()
                .Verify(q => q.Push(It.Is<GameSearchCommand>(c => c.GameIds.Contains(10)), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once);
        }

        [Test]
        public void should_lookup_missing_base_rom_by_dat_crc32_and_queue_retail_search()
        {
            var series = new Platform { Id = 2, Title = "Game Boy Advance", TitleSlug = "gba" };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(2))
                .Returns(series);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindByCrc32("dd88761c"))
                .Returns(new DatEntry { GameName = "Pokemon - FireRed Version (USA, Europe)" });

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(2))
                .Returns(new List<Game>
                {
                    new Game { Id = 42, RegionNumber = 1, Title = "Pokemon - FireRed Version (USA, Europe)", RomFileId = 0 }
                });

            Mocker.GetMock<IRomPatchingService>()
                .Setup(p => p.ApplyPatchToLibrary(It.IsAny<RomPatchRequestModel>()))
                .Returns(new RomPatchResultModel
                {
                    Success = false,
                    BaseRomMissing = true,
                    ExpectedBaseRomCrc32 = "dd88761c",
                    Format = "BPS",
                    Message = "No matching retail base ROM with CRC32 dd88761c was found."
                });

            var result = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 2,
                Title = "Pokemon Orange Islands Beta 5.7",
                DownloadUrl = "https://example.com/orange_islands.bps",
                SearchMissingBaseRom = true
            });

            result.Success.Should().BeFalse();
            result.BaseRomMissing.Should().BeTrue();
            result.BaseRomSearchQueued.Should().BeTrue();
            Mocker.GetMock<IManageCommandQueue>()
                .Verify(q => q.Push(It.Is<GameSearchCommand>(c => c.GameIds.Contains(42)), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once);
        }

        [Test]
        public void should_acquire_patch_and_import_for_region_rom_hack_episode()
        {
            var series = new Platform { Id = 3, Title = "Game Boy Advance", TitleSlug = "gba", Path = Path.GetTempPath() };
            var episode = new Game
            {
                Id = 301,
                PlatformId = 3,
                RegionNumber = GameCatalogProxy.RegionRomHacks,
                Title = "Pokemon Orange Islands (Hack)"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(3))
                .Returns(series);

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.StartsWith("https://romhackplaza.org/?s="))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<a href=\"https://romhackplaza.org/hacks/pokemon-orange-islands\">Pokemon Orange Islands</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://romhackplaza.org/hacks/pokemon-orange-islands")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<div>Platform: Game Boy Advance</div><div>Base ROM: Pokemon - FireRed Version (USA)</div><a href=\"https://romhackplaza.org/files/orange_islands.ips\">Download IPS</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.DownloadFile("https://romhackplaza.org/files/orange_islands.ips", It.IsAny<string>()))
                .Callback<string, string>((_, path) =>
                {
                    File.WriteAllBytes(path, Encoding.ASCII.GetBytes("PATCHEOF"));
                });

            Mocker.GetMock<IRomPatchingService>()
                .Setup(p => p.ApplyPatchToLibrary(It.Is<RomPatchRequestModel>(req =>
                    req.SeriesId == 3 &&
                    req.TargetEpisodeId == 301 &&
                    req.BaseGameTitleHint == "Pokemon - FireRed Version (USA)")))
                .Returns(new RomPatchResultModel
                {
                    Success = true,
                    Format = "IPS",
                    BaseRomName = "Pokemon - FireRed Version (USA).gba",
                    OutputRomPath = "/roms/Nintendo/GBA/ROM Hacks/Pokemon Orange Islands (Hack).gba",
                    OutputCrc32 = "12345678",
                    EpisodeId = 301,
                    EpisodeFileId = 777
                });

            var result = Subject.TryAcquirePatchForGame(series, episode);

            result.Success.Should().BeTrue();
            result.PatchFormat.Should().Be("IPS");
            result.PatchSource.Should().Be("Romhack Plaza");
            result.EpisodeId.Should().Be(301);
            result.EpisodeFileId.Should().Be(777);
            result.BaseRomName.Should().Be("Pokemon - FireRed Version (USA).gba");
        }

        [Test]
        public void should_acquire_patch_and_import_for_region_translations_episode()
        {
            var series = new Platform { Id = 4, Title = "Super Nintendo Entertainment System", TitleSlug = "snes", Path = Path.GetTempPath() };
            var episode = new Game
            {
                Id = 401,
                PlatformId = 4,
                RegionNumber = GameCatalogProxy.RegionTranslations,
                Title = "Bahamut Lagoon [T-En by DeJap]"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(4))
                .Returns(series);

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.StartsWith("https://romhackplaza.org/?s="))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<a href=\"https://romhackplaza.org/translations/bahamut-lagoon\">Bahamut Lagoon</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://romhackplaza.org/translations/bahamut-lagoon")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<div>Platform: Super Nintendo Entertainment System</div><div>Base ROM: Bahamut Lagoon (Japan)</div><a href=\"https://romhackplaza.org/files/bahamut_en.ips\">Download IPS</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.DownloadFile("https://romhackplaza.org/files/bahamut_en.ips", It.IsAny<string>()))
                .Callback<string, string>((_, path) =>
                {
                    File.WriteAllBytes(path, Encoding.ASCII.GetBytes("PATCHEOF"));
                });

            Mocker.GetMock<IRomPatchingService>()
                .Setup(p => p.ApplyPatchToLibrary(It.Is<RomPatchRequestModel>(req =>
                    req.SeriesId == 4 &&
                    req.TargetEpisodeId == 401 &&
                    req.BaseGameTitleHint == "Bahamut Lagoon (Japan)")))
                .Returns(new RomPatchResultModel
                {
                    Success = true,
                    Format = "IPS",
                    BaseRomName = "Bahamut Lagoon (Japan).sfc",
                    OutputRomPath = "/roms/Nintendo/SNES/Translations/Bahamut Lagoon [T-En by DeJap].sfc",
                    OutputCrc32 = "87654321",
                    EpisodeId = 401,
                    EpisodeFileId = 888
                });

            var result = Subject.TryAcquirePatchForGame(series, episode);

            result.Success.Should().BeTrue();
            result.EpisodeId.Should().Be(401);
            result.EpisodeFileId.Should().Be(888);
        }

        [Test]
        public void should_ignore_romhack_plaza_nav_links_and_archive_book_scans()
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.StartsWith("https://romhackplaza.org/?s="))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<a href=\"https://romhackplaza.org/news/secret-of-mana-reborn-historic-update\">Secret of Mana Reborn</a>" +
                    "<a href=\"https://romhackplaza.org/database\">Database</a>" +
                    "<a href=\"https://romhackplaza.org/queue\">Queue</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("archive.org/advancedsearch.php"))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"response\":{\"docs\":[{\"identifier\":\"isbn_9780764112300\",\"title\":\"Barron's Ace\"},{\"identifier\":\"random-book\",\"title\":\"Unrelated Book\"}]}}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://archive.org/metadata/random-book")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"files\":[{\"name\":\"random-book_jp2.zip\",\"size\":\"12345\"},{\"name\":\"other-stuff.zip\",\"size\":\"999\"}]}",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("api.github.com/search/repositories"))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"items\":[]}",
                    HttpStatusCode.OK));

            var results = Subject.SearchCommunitySources("Ace", "atari2600", includeHomebrew: false);

            results.Should().BeEmpty();
            Mocker.GetMock<IHttpClient>()
                .Verify(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("/news/") || r.Url.FullUri.EndsWith("/database") || r.Url.FullUri.EndsWith("/queue"))), Times.Never);
            Mocker.GetMock<IHttpClient>()
                .Verify(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("isbn_9780764112300"))), Times.Never);
        }

        [Test]
        public void should_not_download_html_when_detail_page_has_no_direct_patch_link()
        {
            var series = new Platform { Id = 5, Title = "Atari 2600", TitleSlug = "atari2600" };
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(5))
                .Returns(series);

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://romhackplaza.org/hacks/acid-fish")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<html><body><div>Acid Fish page with no download link</div></body></html>",
                    HttpStatusCode.OK));

            var result = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 5,
                Title = "Acid Fish",
                DownloadUrl = "https://romhackplaza.org/hacks/acid-fish",
                PageUrl = "https://romhackplaza.org/hacks/acid-fish"
            });

            result.Success.Should().BeFalse();
            result.Message.Should().Contain("No direct binary patch download link");
            Mocker.GetMock<IHttpClient>()
                .Verify(c => c.DownloadFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [TestCase("https://romhackplaza.org/files/smw-return.bps", true)]
        [TestCase("https://archive.org/download/smw-hack-pack/patch.ips", true)]
        [TestCase("file:///etc/passwd", false)]
        [TestCase("ftp://example.com/patch.bps", false)]
        [TestCase("http://127.0.0.1:8080/secret", false)]
        [TestCase("http://169.254.169.254/latest/meta-data/", false)]
        [TestCase("http://10.0.0.5/internal", false)]
        [TestCase("http://192.168.1.10/admin", false)]
        [TestCase("http://172.16.0.1/api", false)]
        [TestCase("http://[::1]/local", false)]
        [TestCase("http://localhost:7050/api/v5/system/status", false)]
        public void should_validate_external_http_urls_and_block_ssrf_targets(string url, bool expected)
        {
            RomHackAutomationService.IsSafeExternalHttpUrl(url, out _).Should().Be(expected);
        }

        [Test]
        public void should_block_rom_hack_acquire_with_loopback_url_and_base_rom_outside_library()
        {
            var series = new Platform { Id = 8, Title = "SNES", TitleSlug = "snes", Path = "/roms/SNES" };
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(8))
                .Returns(series);

            var ssrfResult = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 8,
                Title = "Evil Hack",
                DownloadUrl = "http://127.0.0.1:7050/api/v5/config"
            });

            ssrfResult.Success.Should().BeFalse();
            ssrfResult.Message.Should().Contain("Blocked unsafe DownloadUrl");
            Mocker.GetMock<IHttpClient>()
                .Verify(c => c.DownloadFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never);

            var escapeResult = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 8,
                Title = "Traversal Hack",
                DownloadUrl = "https://romhackplaza.org/files/hack.bps",
                BaseRomPath = "/etc/passwd"
            });

            escapeResult.Success.Should().BeFalse();
            escapeResult.Message.Should().Contain("BaseRomPath");
        }

        [Test]
        public void should_record_history_entry_when_patch_is_acquired_and_applied()
        {
            var series = new Platform { Id = 9, Title = "Nintendo 64", TitleSlug = "n64", Path = Path.GetTempPath() };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(9))
                .Returns(series);

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.DownloadFile("https://romhackplaza.org/files/cruisn_hack.bps", It.IsAny<string>()))
                .Callback<string, string>((_, path) =>
                {
                    File.WriteAllBytes(path, Encoding.ASCII.GetBytes("BPS1TEST"));
                });

            Mocker.GetMock<IRomPatchingService>()
                .Setup(p => p.ApplyPatchToLibrary(It.IsAny<RomPatchRequestModel>()))
                .Returns(new RomPatchResultModel
                {
                    Success = true,
                    Format = "BPS",
                    BaseRomName = "Cruis'n World.zip",
                    OutputRomPath = "ROM Hacks/Cruis'n World.zip",
                    EpisodeId = 901,
                    EpisodeFileId = 9901
                });

            var result = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 9,
                TargetEpisodeId = 901,
                Title = "Cruis'n World",
                DownloadUrl = "https://romhackplaza.org/files/cruisn_hack.bps",
                PatchSource = "Romhack Plaza"
            });

            result.Success.Should().BeTrue();
            result.PatchSource.Should().Be("Romhack Plaza");

            Mocker.GetMock<IHistoryRepository>().Verify(
                h => h.Insert(It.Is<GameHistory>(entry =>
                    entry.EventType == GameHistoryEventType.DownloadFolderImported &&
                    entry.PlatformId == 9 &&
                    entry.GameId == 901 &&
                    entry.SourceTitle == "Cruis'n World (BPS Patch)" &&
                    entry.Data["Indexer"] == "Romhack Plaza" &&
                    entry.Data["DownloadClient"] == "Romhack Plaza" &&
                    entry.Data["DownloadUrl"] == "https://romhackplaza.org/files/cruisn_hack.bps" &&
                    entry.Data["Protocol"] == "3" &&
                    entry.Data["FileId"] == "9901")),
                Times.Once);
        }

        [Test]
        public void should_use_internet_archive_s3_credentials_when_downloading_archive_org_patch()
        {
            var series = new Platform { Id = 10, Title = "Sega Genesis", TitleSlug = "genesis", Path = Path.GetTempPath() };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(10))
                .Returns(series);

            Mocker.GetMock<IIndexerFactory>()
                .Setup(f => f.All())
                .Returns(new List<IndexerDefinition>
                {
                    new IndexerDefinition
                    {
                        Implementation = "InternetArchiveIndexer",
                        Settings = new InternetArchiveIndexerSettings
                        {
                            S3AccessKey = "test-access",
                            S3SecretKey = "test-secret"
                        }
                    }
                });

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r =>
                    r.Url.FullUri == "https://archive.org/download/test-item/patch.bps" &&
                    r.Headers["Authorization"] == "LOW test-access:test-secret")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    Encoding.ASCII.GetBytes("BPS1TEST"),
                    HttpStatusCode.OK));

            Mocker.GetMock<IRomPatchingService>()
                .Setup(p => p.ApplyPatchToLibrary(It.IsAny<RomPatchRequestModel>()))
                .Returns(new RomPatchResultModel
                {
                    Success = true,
                    Format = "BPS",
                    BaseRomName = "Sonic.zip",
                    OutputRomPath = "ROM Hacks/Sonic Hack.zip",
                    EpisodeId = 1001,
                    EpisodeFileId = 10001
                });

            var result = Subject.AcquireAndCreate(new RomHackAcquireRequest
            {
                SeriesId = 10,
                TargetEpisodeId = 1001,
                Title = "Sonic Hack",
                DownloadUrl = "https://archive.org/download/test-item/patch.bps"
            });

            result.Success.Should().BeTrue();
            result.PatchSource.Should().Be("Internet Archive");

            Mocker.GetMock<IHttpClient>().Verify(
                c => c.DownloadFile(It.IsAny<string>(), It.IsAny<string>()),
                Times.Never);
        }

        [Test]
        public void should_search_github_for_translations_and_prioritize_japan_base_rom_and_require_dat_verification()
        {
            string capturedGitHubQuery = null;
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("api.github.com/search/repositories"))))
                .Callback<HttpRequest>(r => capturedGitHubQuery = Uri.UnescapeDataString(r.Url.FullUri))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "{\"items\":[]}",
                    HttpStatusCode.OK));

            Subject.SearchCommunitySources("Mother 3", "gba", includeHomebrew: false);
            capturedGitHubQuery.Should().NotBeNull();
            capturedGitHubQuery.Should().Contain("translation");

            var series = new Platform { Id = 12, Title = "Game Boy Advance", TitleSlug = "gba", Path = Path.GetTempPath() };
            var translationEpisode = new Game
            {
                Id = 1201,
                PlatformId = 12,
                RegionNumber = GameCatalogProxy.RegionTranslations,
                Title = "Mother 3 - English Translation"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(12))
                .Returns(series);

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(12))
                .Returns(new List<Game>
                {
                    new Game { Id = 1202, PlatformId = 12, RegionNumber = GameCatalogProxy.RegionUsa, Title = "Mother 3 (USA)" },
                    new Game { Id = 1203, PlatformId = 12, RegionNumber = GameCatalogProxy.RegionJapan, Title = "Mother 3 (Japan)" }
                });

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.StartsWith("https://romhackplaza.org/?s="))))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<a href=\"https://romhackplaza.org/translations/mother-3\">Mother 3 English</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri == "https://romhackplaza.org/translations/mother-3")))
                .Returns<HttpRequest>(r => new HttpResponse(
                    r,
                    new HttpHeader(),
                    "<div>Platform: Game Boy Advance</div><div>Base ROM: Mother 3 (Japan)</div><a href=\"https://romhackplaza.org/files/mother3_en.bps\">Download BPS</a>",
                    HttpStatusCode.OK));

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.DownloadFile("https://romhackplaza.org/files/mother3_en.bps", It.IsAny<string>()))
                .Callback<string, string>((_, path) => File.WriteAllBytes(path, Encoding.ASCII.GetBytes("BPS1TEST")));

            Mocker.GetMock<IRomPatchingService>()
                .Setup(p => p.ApplyPatchToLibrary(It.Is<RomPatchRequestModel>(req =>
                    req.SeriesId == 12 &&
                    req.TargetEpisodeId == 1201 &&
                    req.RequireDatVerification)))
                .Returns(new RomPatchResultModel
                {
                    Success = false,
                    BaseRomMissing = true,
                    Message = "Matching base retail ROM was not found."
                });

            var result = Subject.TryAcquirePatchForGame(series, translationEpisode);

            result.Success.Should().BeFalse();
            result.BaseRomMissing.Should().BeTrue();
            result.BaseRomSearchQueued.Should().BeTrue();
            Mocker.GetMock<IRomPatchingService>().Verify(
                p => p.ApplyPatchToLibrary(It.Is<RomPatchRequestModel>(req => req.RequireDatVerification)),
                Times.Once);
            Mocker.GetMock<IManageCommandQueue>().Verify(
                q => q.Push(
                    It.Is<GameSearchCommand>(c => c.GameIds[0] == 1203),
                    It.IsAny<CommandPriority>(),
                    It.IsAny<CommandTrigger>()),
                Times.Once);
        }
    }
}
