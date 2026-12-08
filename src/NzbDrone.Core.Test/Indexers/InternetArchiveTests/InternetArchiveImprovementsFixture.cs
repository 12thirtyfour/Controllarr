using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.InternetArchive;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Profiles.Delay;
using NzbDrone.Core.Qualities;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Indexers.InternetArchiveTests
{
    [TestFixture]
    public class InternetArchiveImprovementsFixture : TestBase
    {
        [SetUp]
        public void SetUp()
        {
            InternetArchiveIndexer.ClearMetadataCache();
            InternetArchiveParser.ClearParsedManifestCache();
        }

        [Test]
        public void should_boost_uncompressed_dat_verified_rom_without_hashing_compressed_or_collection_files()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                PrimaryArchiveUrls = new[]
                {
                    "https://archive.org/details/primary-first",
                    "https://archive.org/details/primary-second"
                }
            };

            var datMock = new Mock<IDatCacheService>();
            datMock.Setup(d => d.FindBySha1("aaaabbbbccccddddeeeeffff1111222233334444"))
                .Returns(new DatEntry { Sha1 = "aaaabbbbccccddddeeeeffff1111222233334444" });
            datMock.Setup(d => d.FindByCrc32("deadbeef"))
                .Returns(new DatEntry { Crc32 = "deadbeef" });

            var parser = new InternetArchiveParser(settings, datMock.Object);

            const string manifestJson = @"{
                ""result"": [
                    { ""name"": ""Super Mario World (USA).sfc"", ""size"": ""524288"", ""sha1"": ""aaaabbbbccccddddeeeeffff1111222233334444"", ""crc32"": ""11112222"" },
                    { ""name"": ""Super Mario World (USA).zip"", ""size"": ""300000"", ""crc32"": ""deadbeef"" },
                    { ""name"": ""Super Mario World (Europe).sfc"", ""size"": ""524288"", ""crc32"": ""99999999"" }
                ]
            }";

            var req = new IndexerRequest(new NzbDrone.Common.Http.HttpRequest("https://archive.org/metadata/primary-second/files?search=Super+Mario+World#_platform=snes&_platformName=Super+Nintendo"));
            var resp = new IndexerResponse(req, new NzbDrone.Common.Http.HttpResponse(req.HttpRequest, new HttpHeader(), manifestJson));

            var releases = parser.ParseResponse(resp);

            releases.Should().HaveCount(3);
            releases.Should().OnlyContain(r => r.PrimaryArchiveRank == 2);

            var rawVerified = releases.Single(r => r.Title == "Super Mario World (USA).sfc");
            rawVerified.IsDatVerifiedHash.Should().BeTrue();

            // Outer zip hash must NOT be treated as inner ROM DAT verification
            var compressed = releases.Single(r => r.Title == "Super Mario World (USA).zip");
            compressed.IsDatVerifiedHash.Should().BeFalse();

            // Unmatched file must still be returned (never rejected pre-download)
            var unmatched = releases.Single(r => r.Title == "Super Mario World (Europe).sfc");
            unmatched.IsDatVerifiedHash.Should().BeFalse();
        }

        [Test]
        public void should_rank_dat_verified_and_primary_archive_order_higher_in_comparer()
        {
            var delayProfileService = new Mock<IDelayProfileService>();
            delayProfileService.Setup(d => d.BestForTags(It.IsAny<HashSet<int>>()))
                .Returns(new DelayProfile { PreferredProtocol = DownloadProtocol.Unknown });

            var comparer = new DownloadDecisionComparer(new Mock<IConfigService>().Object, delayProfileService.Object);

            var verifiedRank2 = MakeDecision("Game A", DownloadProtocol.Http, isDatVerified: true, primaryArchiveRank: 2);
            var unverifiedRank1 = MakeDecision("Game B", DownloadProtocol.Http, isDatVerified: false, primaryArchiveRank: 1);
            var unverifiedRank2 = MakeDecision("Game C", DownloadProtocol.Http, isDatVerified: false, primaryArchiveRank: 2);
            var unverifiedGlobal = MakeDecision("Game D", DownloadProtocol.Http, isDatVerified: false, primaryArchiveRank: 0);

            comparer.Compare(verifiedRank2, unverifiedRank1).Should().BeGreaterThan(0);
            comparer.Compare(unverifiedRank1, unverifiedRank2).Should().BeGreaterThan(0);
            comparer.Compare(unverifiedRank2, unverifiedGlobal).Should().BeGreaterThan(0);
        }

        [Test]
        public void should_include_global_sort_by_downloads_and_avoid_tier1_short_circuit_for_single_game()
        {
            var generator = new InternetArchiveRequestGenerator
            {
                Settings = new InternetArchiveIndexerSettings
                {
                    PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
                }
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "Super Nintendo", TitleSlug = "snes" },
                Episodes = new List<Game> { new Game { Title = "Chrono Trigger" } },
                InteractiveSearch = false
            };

            var chain = generator.GetSearchRequests(criteria);
            var tier0Urls = chain.GetTier(0).SelectMany(p => p).Select(r => r.Url.FullUri).ToList();

            tier0Urls.Should().Contain(u => u.Contains("/metadata/htgdb-gamepacks/files"));
            tier0Urls.Should().Contain(u => u.Contains("/advancedsearch.php") && u.Contains("sort[]=downloads+desc"));
        }

        [Test]
        public async Task should_resolve_single_game_compress_hit_to_direct_download_url()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                PrimaryArchiveUrls = Array.Empty<string>()
            };

            var httpMock = new Mock<IHttpClient>();
            httpMock.Setup(h => h.ExecuteAsync(It.IsAny<NzbDrone.Common.Http.HttpRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((NzbDrone.Common.Http.HttpRequest req, CancellationToken _) =>
                {
                    if (req.Url.FullUri.Contains("/advancedsearch.php", StringComparison.OrdinalIgnoreCase))
                    {
                        const string searchJson = @"{
                            ""response"": {
                                ""numFound"": 1,
                                ""start"": 0,
                                ""docs"": [
                                    {
                                        ""identifier"": ""chrono-trigger-snes-item"",
                                        ""title"": ""Chrono Trigger (USA) SNES"",
                                        ""mediatype"": ""software"",
                                        ""item_size"": 4194304
                                    }
                                ]
                            }
                        }";
                        return new NzbDrone.Common.Http.HttpResponse(req, new HttpHeader(), searchJson);
                    }

                    const string filesJson = @"{
                        ""result"": [
                            { ""name"": ""Chrono Trigger (USA).sfc"", ""size"": ""4194304"", ""sha1"": ""1111222233334444555566667777888899990000"" }
                        ]
                    }";
                    return new NzbDrone.Common.Http.HttpResponse(req, new HttpHeader(), filesJson);
                });

            var indexer = new InternetArchiveIndexer(
                httpMock.Object,
                new Mock<IIndexerStatusService>().Object,
                new Mock<IConfigService>().Object,
                new Mock<NzbDrone.Core.Parser.IParsingService>().Object,
                LogManager.GetCurrentClassLogger(),
                new Mock<ILocalizationService>().Object)
            {
                Definition = new IndexerDefinition { Id = 1, Name = "InternetArchive", Settings = settings }
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "Super Nintendo", TitleSlug = "snes" },
                Episodes = new List<Game> { new Game { Title = "Chrono Trigger" } }
            };

            var results = await indexer.Fetch(criteria);

            results.Should().ContainSingle();
            results[0].DownloadUrl.Should().Be("https://archive.org/download/chrono-trigger-snes-item/Chrono%20Trigger%20%28USA%29.sfc");
        }

        [Test]
        public async Task should_retry_transient_503_and_succeed_in_send_with_redirects()
        {
            NzbDrone.Core.Download.Clients.InternetArchive.InternetArchive.RetryDelayOverrideForTests = TimeSpan.Zero;
            try
            {
                var attempts = 0;
                var handler = new StubMessageHandler(_ =>
                {
                    attempts++;
                    if (attempts < 3)
                    {
                        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                    }

                    return new HttpResponseMessage(HttpStatusCode.OK);
                });

                using var client = new System.Net.Http.HttpClient(handler);
                using var response = await NzbDrone.Core.Download.Clients.InternetArchive.InternetArchive.SendWithRedirectsAsync(
                    client,
                    "https://archive.org/download/item/game.zip",
                    null);

                response.Should().NotBeNull();
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                attempts.Should().Be(3);
            }
            finally
            {
                NzbDrone.Core.Download.Clients.InternetArchive.InternetArchive.RetryDelayOverrideForTests = null;
            }
        }

        [Test]
        public void should_not_support_rss_sync_on_internet_archive_indexer()
        {
            var indexer = new InternetArchiveIndexer(
                new Mock<IHttpClient>().Object,
                new Mock<IIndexerStatusService>().Object,
                new Mock<IConfigService>().Object,
                new Mock<NzbDrone.Core.Parser.IParsingService>().Object,
                LogManager.GetCurrentClassLogger(),
                new Mock<ILocalizationService>().Object);

            indexer.SupportsRss.Should().BeFalse();
        }

        [Test]
        public void should_prefer_clean_disc_dump_over_nkit_iso_in_decision_comparer()
        {
            var delayService = new Mock<IDelayProfileService>();
            delayService.Setup(d => d.BestForTags(It.IsAny<HashSet<int>>()))
                .Returns(new DelayProfile { PreferredProtocol = DownloadProtocol.Http });

            var comparer = new DownloadDecisionComparer(
                new Mock<IConfigService>().Object,
                delayService.Object);

            var nkitRelease = MakeDecision("Animal Crossing - City Folk (USA).nkit.iso", DownloadProtocol.Http, false, 0);
            var cleanRelease = MakeDecision("Animal Crossing - City Folk (USA).rvz", DownloadProtocol.Http, false, 0);

            comparer.Compare(cleanRelease, nkitRelease).Should().BeGreaterThan(0);
            comparer.Compare(nkitRelease, cleanRelease).Should().BeLessThan(0);
        }

        private static DownloadDecision MakeDecision(string title, DownloadProtocol protocol, bool isDatVerified, int primaryArchiveRank)
        {
            var remote = new RemoteGame
            {
                Series = new Platform { Id = 1, Title = "Super Nintendo", TitleSlug = "snes", Tags = new HashSet<int>() },
                Episodes = new List<Game> { new Game { Id = 10, GameNumber = 1, Title = title } },
                ParsedEpisodeInfo = new ParsedGameInfo
                {
                    Quality = new QualityModel(Quality.VerifiedGoodDump),
                    EpisodeNumbers = new[] { 1 }
                },
                Release = new ReleaseInfo
                {
                    Title = title,
                    DownloadProtocol = protocol,
                    IsDatVerifiedHash = isDatVerified,
                    PrimaryArchiveRank = primaryArchiveRank
                }
            };

            return new DownloadDecision(remote);
        }

        private sealed class StubMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

            public StubMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(_responder(request));
            }
        }
    }
}
