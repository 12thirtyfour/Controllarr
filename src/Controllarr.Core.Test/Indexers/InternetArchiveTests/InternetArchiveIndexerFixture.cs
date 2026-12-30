using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Http;
using Controllarr.Core.Indexers;
using Controllarr.Core.Indexers.InternetArchive;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Indexers.InternetArchiveTests
{
    [TestFixture]
    public class InternetArchiveIndexerFixture : CoreTest<InternetArchiveIndexer>
    {
        [SetUp]
        public void Setup()
        {
            InternetArchiveIndexer.ClearMetadataCache();
            InternetArchiveParser.ClearParsedManifestCache();
            Subject.Definition = new IndexerDefinition
            {
                Name = "InternetArchive",
                Settings = new InternetArchiveIndexerSettings
                {
                    BaseUrl = "https://archive.org",
                    Collections = new[] { "no-intro_romsets", "redump", "softwarelibrary" }
                }
            };
        }

        [Test]
        public void should_parse_recent_feed_from_InternetArchive()
        {
            var jsonResponse = @"{
                ""responseHeader"": { ""status"": 0, ""QTime"": 10 },
                ""response"": {
                    ""numFound"": 1,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""snes_no_intro_romset"",
                            ""title"": ""Super Nintendo Entertainment System (No-Intro)"",
                            ""mediatype"": ""software"",
                            ""collection"": [""no-intro_romsets""],
                            ""date"": ""2021-01-01T00:00:00Z"",
                            ""publicdate"": ""2021-01-01T00:00:00Z"",
                            ""item_size"": 104857600,
                            ""downloads"": 500
                        }
                    ]
                }
            }";

            var url = "https://archive.org/advancedsearch.php?q=test";
            var releases = Subject.GetParser().ParseResponse(new IndexerResponse(
                new IndexerRequest(url, HttpAccept.Json),
                new HttpResponse(new HttpRequest(url), new HttpHeader(), jsonResponse)));

            releases.Should().HaveCount(1);
            var release = releases.First();

            release.Guid.Should().Be("IA-snes_no_intro_romset");
            release.Title.Should().Be("Super Nintendo Entertainment System (No-Intro)");
            release.DownloadProtocol.Should().Be(DownloadProtocol.Http);
            release.DownloadUrl.Should().Be("https://archive.org/compress/snes_no_intro_romset");
            release.InfoUrl.Should().Be("https://archive.org/details/snes_no_intro_romset");
            release.Size.Should().Be(104857600);
            release.PublishDate.Should().Be(DateTime.Parse("2021-01-01T00:00:00Z").ToUniversalTime());
            release.RequiresCredentials.Should().BeFalse();
        }

        [Test]
        public void should_mark_requires_credentials_true_when_doc_is_access_restricted()
        {
            var jsonResponse = @"{
                ""response"": {
                    ""numFound"": 1,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""restricted_rom"",
                            ""title"": ""Restricted ROM"",
                            ""access-restricted-item"": ""true"",
                            ""item_size"": 1024
                        }
                    ]
                }
            }";

            var url = "https://archive.org/advancedsearch.php?q=test";
            var releases = Subject.GetParser().ParseResponse(new IndexerResponse(
                new IndexerRequest(url, HttpAccept.Json),
                new HttpResponse(new HttpRequest(url), new HttpHeader(), jsonResponse)));

            releases.Should().HaveCount(1);
            releases.First().RequiresCredentials.Should().BeTrue();
        }

        [Test]
        public void should_mark_requires_credentials_true_when_indexer_setting_is_enabled()
        {
            var settings = (InternetArchiveIndexerSettings)Subject.Definition.Settings;
            settings.RequireCredentials = true;

            var jsonResponse = @"{
                ""response"": {
                    ""numFound"": 1,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""public_rom"",
                            ""title"": ""Public ROM"",
                            ""item_size"": 1024
                        }
                    ]
                }
            }";

            var url = "https://archive.org/advancedsearch.php?q=test";
            var releases = Subject.GetParser().ParseResponse(new IndexerResponse(
                new IndexerRequest(url, HttpAccept.Json),
                new HttpResponse(new HttpRequest(url), new HttpHeader(), jsonResponse)));

            releases.Should().HaveCount(1);
            releases.First().RequiresCredentials.Should().BeTrue();
        }

        [Test]
        public void should_generate_recent_request_with_collections()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                Collections = new[] { "no-intro_romsets", "redump" }
            };

            var generator = new InternetArchiveRequestGenerator { Settings = settings };
            var requests = generator.GetRecentRequests().GetAllTiers().SelectMany(x => x).ToList();

            requests.Should().HaveCount(3);
            requests[0].HttpRequest.Url.FullUri.Should().Be("https://archive.org/metadata/no-intro_romsets/files");
            requests[1].HttpRequest.Url.FullUri.Should().Be("https://archive.org/metadata/redump/files");

            var request = requests[2];
            request.HttpRequest.Url.FullUri.Should().Contain("advancedsearch.php");
            request.HttpRequest.Url.FullUri.Should().Contain("collection%3Ano-intro_romsets");
            request.HttpRequest.Url.FullUri.Should().Contain("collection%3Aredump");
            request.HttpRequest.Url.FullUri.Should().Contain("output=json");
        }

        [Test]
        public void should_generate_search_request_with_primary_archives_and_fallback()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
            };

            var generator = new InternetArchiveRequestGenerator { Settings = settings };
            var criteria = new SingleEpisodeSearchCriteria
            {
                SceneTitles = new List<string> { "Super Mario World" }
            };

            var requests = generator.GetSearchRequests(criteria).GetAllTiers().SelectMany(x => x).ToList();

            requests.Should().HaveCount(3);

            // Tier 1: Query primary archive metadata directly for single ROM files
            requests[0].HttpRequest.Url.FullUri.Should().Contain("/metadata/htgdb-gamepacks/files?search=Super%20Mario%20World");

            // Tier 2: Fallback query across collection
            requests[1].HttpRequest.Url.FullUri.Should().Contain("advancedsearch.php");
            requests[1].HttpRequest.Url.FullUri.Should().Contain("collection%3Ahtgdb-gamepacks");
            requests[1].HttpRequest.Url.FullUri.Should().Contain("Super%20Mario%20World");

            // Tier 3: Broad search across Internet Archive software library
            requests[2].HttpRequest.Url.FullUri.Should().Contain("advancedsearch.php");
            requests[2].HttpRequest.Url.FullUri.Should().Contain("mediatype%3Asoftware");
            requests[2].HttpRequest.Url.FullUri.Should().Contain("Super%20Mario%20World");
        }

        [Test]
        public void should_generate_search_request_without_primary_archives()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = Array.Empty<string>()
            };

            var generator = new InternetArchiveRequestGenerator { Settings = settings };
            var criteria = new SingleEpisodeSearchCriteria
            {
                SceneTitles = new List<string> { "Super Mario World" }
            };

            var requests = generator.GetSearchRequests(criteria).GetAllTiers().SelectMany(x => x).ToList();

            requests.Should().HaveCount(1);
            requests[0].HttpRequest.Url.FullUri.Should().Contain("advancedsearch.php");
            requests[0].HttpRequest.Url.FullUri.Should().Contain("Super%20Mario%20World");
        }

        [Test]
        public async Task should_handle_empty_response_gracefully()
        {
            var jsonResponse = @"{ ""response"": { ""numFound"": 0, ""start"": 0, ""docs"": [] } }";

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), jsonResponse));

            var releases = await Subject.FetchRecent();

            releases.Should().BeEmpty();
        }

        [Test]
        public void should_validate_default_settings()
        {
            var settings = new InternetArchiveIndexerSettings();
            var validationResult = settings.Validate();

            validationResult.IsValid.Should().BeTrue();
        }

        [TestCase("https://archive.org/details/htgdb-gamepacks", "htgdb-gamepacks")]
        [TestCase("https://archive.org/details/htgdb-gamepacks/", "htgdb-gamepacks")]
        [TestCase("https://archive.org/download/htgdb-gamepacks", "htgdb-gamepacks")]
        [TestCase("htgdb-gamepacks", "htgdb-gamepacks")]
        [TestCase("https://archive.org/details/no-intro-rom-sets/item", "no-intro-rom-sets")]
        public void should_extract_identifier_from_archive_urls(string inputUrl, string expectedId)
        {
            InternetArchiveIndexerSettings.ExtractIdentifier(inputUrl).Should().Be(expectedId);
        }

        [Test]
        public void should_parse_metadata_files_response_for_primary_archive()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
            };

            var parser = new InternetArchiveParser(settings);
            var metadataJson = @"{
                ""result"": [
                    { ""name"": ""@ = MiSTer Ready.txt"", ""size"": ""181"", ""format"": ""Text"" },
                    { ""name"": ""Super Mario World (USA).sfc"", ""size"": ""524288"", ""format"": ""ROM"", ""mtime"": 1600000000, ""private"": ""false"" },
                    { ""name"": ""Chrono Trigger (USA).sfc"", ""size"": ""4194304"", ""format"": ""ROM"", ""mtime"": 1600000000, ""private"": ""true"" }
                ]
            }";

            var request = new HttpRequest("https://archive.org/metadata/htgdb-gamepacks/files?search=Super%20Mario%20World");
            var response = new HttpResponse(request, new HttpHeader(), metadataJson);
            var indexerResponse = new IndexerResponse(new IndexerRequest(request), response);

            var releases = parser.ParseResponse(indexerResponse);

            releases.Should().HaveCount(1);
            var release = releases.First();
            release.Title.Should().Be("Super Mario World (USA).sfc");
            release.DownloadUrl.Should().Be("https://archive.org/download/htgdb-gamepacks/Super%20Mario%20World%20%28USA%29.sfc");
            release.InfoUrl.Should().Be("https://archive.org/details/htgdb-gamepacks");
            release.Size.Should().Be(524288);
            release.RequiresCredentials.Should().BeFalse();
        }

        [Test]
        public void should_parse_search_response_when_title_is_array_of_strings()
        {
            var parser = new InternetArchiveParser(new InternetArchiveIndexerSettings());
            var json = @"{
                ""response"": {
                    ""numFound"": 1,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""2003_11_27_DPCS0803"",
                            ""title"": [""2003-11-27 DPCS0803"", ""2003 11 27 DPCS0803""],
                            ""mediatype"": [""software""],
                            ""date"": [""2003-11-27""],
                            ""publicdate"": ""2020-01-01T00:00:00Z"",
                            ""item_size"": 123456
                        }
                    ]
                }
            }";

            var request = new HttpRequest("https://archive.org/advancedsearch.php?q=test");
            var response = new HttpResponse(request, new HttpHeader(), json);
            var indexerResponse = new IndexerResponse(new IndexerRequest(request), response);

            var releases = parser.ParseResponse(indexerResponse);

            releases.Should().HaveCount(1);
            releases[0].Title.Should().Be("2003-11-27 DPCS0803");
            releases[0].Guid.Should().Be("IA-2003_11_27_DPCS0803");
            releases[0].Size.Should().Be(123456);
        }

        [Test]
        public void should_scope_query_strictly_to_primary_archives_when_configured()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
            };

            var generator = new InternetArchiveRequestGenerator { Settings = settings };
            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "Nintendo Entertainment System", TitleSlug = "nes" },
                Episodes = new List<Game> { new Game { Title = "106 Games" } }
            };

            var requests = generator.GetSearchRequests(criteria).GetAllTiers().SelectMany(x => x).ToList();
            var pagedRequest = requests.FirstOrDefault(r => r.HttpRequest.Url.FullUri.Contains("advancedsearch.php"));

            pagedRequest.Should().NotBeNull();
            var uri = pagedRequest.HttpRequest.Url.FullUri;
            uri.Should().Contain("htgdb-gamepacks");
            uri.Should().NotContain("OR+mediatype%3Asoftware");
        }

        [Test]
        public void should_pass_test_connection_when_probe_is_successful()
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), "{}"));

            var failures = Subject.Test();

            failures.IsValid.Should().BeTrue();
            failures.Errors.Should().BeEmpty();
        }

        [Test]
        public void should_fail_test_connection_when_auth_error_returned()
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), new byte[0], System.Net.HttpStatusCode.Unauthorized));

            var failures = Subject.Test();

            failures.IsValid.Should().BeFalse();
            failures.Errors.Should().HaveCount(1);
            failures.Errors.First().ErrorMessage.Should().Contain("authentication failed");
        }

        [Test]
        public void should_parse_metadata_files_response_for_primary_archive_with_platform_hash_parameter()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/chd_segacd" }
            };

            var parser = new InternetArchiveParser(settings);
            var metadataJson = @"{
                ""result"": [
                    { ""name"": ""@ = Sega CD Directory.txt"", ""size"": ""181"", ""format"": ""Text"" },
                    { ""name"": ""Sonic CD (USA).chd"", ""size"": ""471859200"", ""format"": ""CHD"", ""mtime"": 1600000000, ""private"": ""false"" },
                    { ""name"": ""Sonic The Hedgehog CD (USA).chd"", ""size"": ""471859200"", ""format"": ""CHD"", ""mtime"": 1600000000, ""private"": ""false"" },
                    { ""name"": ""Sonic_CD_(Japan).chd"", ""size"": ""460000000"", ""format"": ""CHD"", ""mtime"": 1600000000, ""private"": ""false"" },
                    { ""name"": ""Snatcher (USA).chd"", ""size"": ""524288000"", ""format"": ""CHD"", ""mtime"": 1600000000, ""private"": ""false"" }
                ]
            }";

            var request = new HttpRequest("https://archive.org/metadata/chd_segacd/files?search=Sonic%20CD#_platform=segacd&_platformName=Sega%20CD");
            var response = new HttpResponse(request, new HttpHeader(), metadataJson);
            var indexerResponse = new IndexerResponse(new IndexerRequest(request), response);

            var releases = parser.ParseResponse(indexerResponse);

            releases.Should().HaveCount(3);
            releases.Should().Contain(r => r.Title == "Sonic CD (USA).chd" && r.DownloadUrl == "https://archive.org/download/chd_segacd/Sonic%20CD%20%28USA%29.chd");
            releases.Should().Contain(r => r.Title == "Sonic The Hedgehog CD (USA).chd");
            releases.Should().Contain(r => r.Title == "Sonic_CD_(Japan).chd");
            releases.Should().NotContain(r => r.Title.Contains("Snatcher"));
            releases.First().Size.Should().Be(471859200);
        }

        [Test]
        public void should_exclude_primary_archive_collection_itself_and_huge_archives_from_search_results()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/chd_segacd" }
            };

            var parser = new InternetArchiveParser(settings);
            var searchJson = @"{
                ""response"": {
                    ""numFound"": 2,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""chd_segacd"",
                            ""title"": ""Sega CD Complete CHD Collection"",
                            ""mediatype"": ""software"",
                            ""item_size"": 506806149120
                        },
                        {
                            ""identifier"": ""sonic_cd_standalone_release"",
                            ""title"": ""Sonic CD (USA)"",
                            ""mediatype"": ""software"",
                            ""subject"": [""Sega CD""],
                            ""item_size"": 471859200
                        }
                    ]
                }
            }";

            var request = new HttpRequest("https://archive.org/advancedsearch.php?q=Sonic%20CD#_platform=segacd");
            var response = new HttpResponse(request, new HttpHeader(), searchJson);
            var indexerResponse = new IndexerResponse(new IndexerRequest(request), response);

            var releases = parser.ParseResponse(indexerResponse);

            releases.Should().HaveCount(1);
            releases[0].Guid.Should().Be("IA-sonic_cd_standalone_release");
            releases[0].Title.Should().Be("Sonic CD (USA)");
            releases[0].Size.Should().Be(471859200);
        }

        [Test]
        public void should_generate_single_collection_request_for_primary_archives_without_search_query()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/nointro.nes" }
            };

            var generator = new InternetArchiveRequestGenerator { Settings = settings };
            var criteria = new SeasonSearchCriteria
            {
                Series = new Platform { Title = "Nintendo Entertainment System", TitleSlug = "nes" },
                IsPlatformCollectionSearch = true,
                SceneTitles = new List<string> { "NES", "Nintendo Entertainment System", "NES romset" }
            };

            var requests = generator.GetSearchRequests(criteria).GetAllTiers().SelectMany(x => x).ToList();

            // Tier 1 should have exactly one request for the primary archive without ?search= query
            var tier1 = requests.First();
            tier1.HttpRequest.Url.FullUri.Should().Be("https://archive.org/metadata/nointro.nes/files#_platform=nes&_platformName=Nintendo%20Entertainment%20System&_collection=true");
        }

        [Test]
        public void should_parse_collection_zip_file_as_season_pack_from_primary_archive()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/nointro.nes" }
            };

            var parser = new InternetArchiveParser(settings);
            var metadataJson = @"{
                ""result"": [
                    { ""name"": ""Nintendo - Nintendo Entertainment System.zip"", ""size"": ""123456789"", ""format"": ""ZIP"" },
                    { ""name"": ""readme.txt"", ""size"": ""100"", ""format"": ""Text"" },
                    { ""name"": ""Super Mario Bros (USA).nes"", ""size"": ""40960"", ""format"": ""ROM"" }
                ]
            }";

            var request = new HttpRequest("https://archive.org/metadata/nointro.nes/files#_platform=nes&_platformName=Nintendo%20Entertainment%20System&_collection=true");
            var response = new HttpResponse(request, new HttpHeader(), metadataJson);
            var indexerResponse = new IndexerResponse(new IndexerRequest(request), response);

            var releases = parser.ParseResponse(indexerResponse);

            releases.Should().HaveCount(1);
            var release = releases.First();
            release.Title.Should().Be("Nintendo - Nintendo Entertainment System.zip");
            release.DownloadUrl.Should().Be("https://archive.org/download/nointro.nes/Nintendo%20-%20Nintendo%20Entertainment%20System.zip");
            release.ParsedRomInfo.Should().NotBeNull();
            release.ParsedRomInfo.IsFullSetArchive.Should().BeTrue();
        }

        [Test]
        public void should_parse_matching_platform_packs_from_multi_platform_primary_archive()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/download/htgdb-gamepacks" }
            };

            var parser = new InternetArchiveParser(settings);
            var metadataJson = @"{
                ""result"": [
                    { ""name"": ""@Genesis - MegaSD Mega EverDrive 2024-01-03.zip"", ""size"": ""123456789"", ""format"": ""ZIP"" },
                    { ""name"": ""@Genesis - MegaSD Mega EverDrive Game Series Collections 2024-01-03.zip"", ""size"": ""98765432"", ""format"": ""ZIP"" },
                    { ""name"": ""@SNES - SD2SNES - Super EverDrive 2023-12-12.zip"", ""size"": ""234567890"", ""format"": ""ZIP"" },
                    { ""name"": ""@MiSTer Pack 2023-06-09.7z"", ""size"": ""345678901"", ""format"": ""7z"" },
                    { ""name"": ""@SPC Music 2023-12-26.zip"", ""size"": ""45678901"", ""format"": ""ZIP"" }
                ]
            }";

            var request = new HttpRequest("https://archive.org/metadata/htgdb-gamepacks/files#_platform=genesis&_platformName=Sega%20Genesis&_collection=true");
            var response = new HttpResponse(request, new HttpHeader(), metadataJson);
            var indexerResponse = new IndexerResponse(new IndexerRequest(request), response);

            var releases = parser.ParseResponse(indexerResponse);

            releases.Should().HaveCount(2);
            releases.Select(r => r.Title).Should().BeEquivalentTo(new[]
            {
                "@Genesis - MegaSD Mega EverDrive 2024-01-03.zip",
                "@Genesis - MegaSD Mega EverDrive Game Series Collections 2024-01-03.zip"
            });
            releases.Should().OnlyContain(r => r.ParsedRomInfo != null && r.ParsedRomInfo.IsFullSetArchive);
        }

        [Test]
        public void should_include_global_ia_search_for_64dd_collection_and_pokemon_ruby_without_publicdate_sort()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
            };
            var generator = new InternetArchiveRequestGenerator { Settings = settings };

            var collectionCriteria = new Controllarr.Core.IndexerSearch.Definitions.SeasonSearchCriteria
            {
                Series = new Controllarr.Core.Platforms.Platform { Title = "Nintendo 64DD", TitleSlug = "64dd" },
                IsPlatformCollectionSearch = true,
                SceneTitles = new List<string> { "@64DD", "[Nintendo - Nintendo 64DD" }
            };

            var collectionChain = generator.GetSearchRequests(collectionCriteria);
            collectionChain.Tiers.Should().Be(3);
            var broadCollectionUrls = collectionChain.GetTier(2).SelectMany(p => p).Select(r => r.Url.FullUri).ToList();
            broadCollectionUrls.Should().Contain(u => u.Contains("advancedsearch.php") && u.Contains("mediatype%3Adata") && !u.Contains("publicdate+desc"));

            var singleCriteria = new Controllarr.Core.IndexerSearch.Definitions.SingleEpisodeSearchCriteria
            {
                Series = new Controllarr.Core.Platforms.Platform { Title = "Game Boy Advance", TitleSlug = "gba" },
                Episodes = new List<Controllarr.Core.Platforms.Game> { new Controllarr.Core.Platforms.Game { Title = "Pokemon - Ruby Version (USA)" } },
                InteractiveSearch = true
            };

            var singleChain = generator.GetSearchRequests(singleCriteria);
            var interactiveUrls = singleChain.GetTier(0).SelectMany(p => p).Select(r => r.Url.FullUri).ToList();
            interactiveUrls.Should().Contain(u => u.Contains("advancedsearch.php") && u.Contains("Pokemon") && u.Contains("Ruby") && !u.Contains("publicdate+desc"));
        }

        [Test]
        public void should_create_separate_pageable_requests_for_each_preferred_archive_and_scrutinize_global_context()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[]
                {
                    "https://archive.org/details/htgdb-gamepacks",
                    "https://archive.org/details/retro-roms-pack"
                }
            };
            var generator = new InternetArchiveRequestGenerator { Settings = settings };

            var collectionCriteria = new Controllarr.Core.IndexerSearch.Definitions.SeasonSearchCriteria
            {
                Series = new Controllarr.Core.Platforms.Platform { Title = "Virtual Boy", TitleSlug = "vb" },
                IsPlatformCollectionSearch = true
            };

            var chain = generator.GetSearchRequests(collectionCriteria);
            chain.Tiers.Should().Be(3);
            chain.GetTier(0).Should().HaveCount(2);

            var parser = new InternetArchiveParser(settings);
            var globalSearchJson = @"{
                ""response"": {
                    ""numFound"": 5,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""virtual-boy-reference-set"",
                            ""title"": ""Complete No-Intro Reference Set"",
                            ""mediatype"": ""software"",
                            ""collection"": [""roms"", ""virtualboy_library""],
                            ""subject"": [""Nintendo Virtual Boy"", ""ROMSet""]
                        },
                        {
                            ""identifier"": ""vb-manual-scans"",
                            ""title"": ""Virtual Boy Instruction Manuals"",
                            ""mediatype"": ""texts""
                        },
                        {
                            ""identifier"": ""virtual-boy-ost"",
                            ""title"": ""Virtual Boy Original Soundtrack OST"",
                            ""mediatype"": ""software""
                        },
                        {
                            ""identifier"": ""gba-complete-set"",
                            ""title"": ""Complete ROM Collection"",
                            ""mediatype"": ""software"",
                            ""subject"": [""Game Boy Advance""]
                        },
                        {
                            ""identifier"": ""dos-virtual-boy-promo"",
                            ""title"": ""Virtual Boy Promo Pack"",
                            ""mediatype"": ""software"",
                            ""collection"": [""softwarelibrary_msdos_games""]
                        }
                    ]
                }
            }";

            var request = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=vb&_platformName=Virtual%20Boy&_collection=true");
            var response = new HttpResponse(request, new HttpHeader(), globalSearchJson);
            var releases = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), response));

            releases.Should().HaveCount(1);
            releases[0].Guid.Should().Be("IA-virtual-boy-reference-set");
            releases[0].Origin.Should().Contain("virtual-boy-reference-set");
            releases[0].Origin.Should().Contain("Nintendo Virtual Boy");
            releases[0].ParsedRomInfo.IsFullSetArchive.Should().BeTrue();
        }

        [Test]
        public void should_search_and_parse_pokemon_ruby_gba_without_hyphen_lucene_error()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
            };
            var generator = new InternetArchiveRequestGenerator { Settings = settings };

            var singleCriteria = new Controllarr.Core.IndexerSearch.Definitions.SingleEpisodeSearchCriteria
            {
                Series = new Controllarr.Core.Platforms.Platform { Title = "Game Boy Advance", TitleSlug = "gba" },
                Episodes = new List<Controllarr.Core.Platforms.Game> { new Controllarr.Core.Platforms.Game { Title = "Pokemon - Ruby" } },
                InteractiveSearch = true
            };

            var chain = generator.GetSearchRequests(singleCriteria);
            var urls = chain.GetTier(0).SelectMany(p => p).Select(r => Uri.UnescapeDataString(r.Url.FullUri)).ToList();

            urls.Should().NotContain(u => u.Contains("AND - AND"));
            urls.Should().NotContain(u => u.Contains("collection:https://"));
            urls.Should().Contain(u => !u.Contains("htgdb-gamepacks") && u.Contains("title:(Pokemon AND Ruby)") && u.Contains("\"gba\""));

            var parser = new InternetArchiveParser(settings);
            var searchJson = @"{
                ""response"": {
                    ""numFound"": 5,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""pokemon_ruby-version-u-v-1.1"",
                            ""title"": ""Pokémon Ruby Version ( U) ( V 1.1)"",
                            ""mediatype"": ""software"",
                            ""collection"": [""miscconsoles"", ""consolelivingroom"", ""fav-ps2_gamer"", ""fav-segadude113""],
                            ""subject"": [""GBA"", ""Pokemon""],
                            ""item_size"": 16917234
                        },
                        {
                            ""identifier"": ""pokemon-sapphire-usa-europe"",
                            ""title"": ""Pokemon Sapphire (USA, Europe)"",
                            ""mediatype"": ""software"",
                            ""collection"": [""roms"", ""fav-dreamcast_fan""],
                            ""subject"": [""Game Boy Advance"", ""Pokemon""],
                            ""item_size"": 16777216
                        },
                        {
                            ""identifier"": ""fireemerald-0.7"",
                            ""title"": ""FireEmerald v0.7"",
                            ""mediatype"": ""software"",
                            ""subject"": [""Pokemon"", ""ROM hack"", ""GBA""],
                            ""item_size"": 29655730
                        },
                        {
                            ""identifier"": ""pokemon-diamond-europe"",
                            ""title"": ""Pokemon Diamond (Europe)"",
                            ""mediatype"": ""software"",
                            ""subject"": [""DS"", ""Nintendo"", ""Pokemon""],
                            ""item_size"": 28325829
                        },
                        {
                            ""identifier"": ""github.com-TwitchPlaysPokemon-metronome-sapphire"",
                            ""title"": ""github.com-TwitchPlaysPokemon-metronome-sapphire"",
                            ""mediatype"": ""software"",
                            ""subject"": [""GitHub"", ""code"", ""software"", ""git""],
                            ""item_size"": 53205304
                        }
                    ]
                }
            }";

            var request = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=gba&_platformName=Game%20Boy%20Advance&_searchTerm=Pokemon%20-%20Ruby%20Version");
            var response = new HttpResponse(request, new HttpHeader(), searchJson);
            var releases = parser.ParseResponse(new IndexerResponse(new IndexerRequest(request), response));

            releases.Should().HaveCount(1);
            releases[0].Guid.Should().Be("IA-pokemon_ruby-version-u-v-1.1");
            releases[0].Origin.Should().NotContain("fav-");
            releases[0].Container.Should().Be("ZIP");
            releases[0].ParsedRomInfo.Regions.Should().Contain("U");
            releases[0].ParsedRomInfo.Version.Should().Be("1.1");

            var sapphireRequest = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=gba&_platformName=Game%20Boy%20Advance&_searchTerm=Pokemon%20-%20Sapphire%20Version");
            var sapphireResponse = new HttpResponse(sapphireRequest, new HttpHeader(), searchJson);
            var sapphireReleases = parser.ParseResponse(new IndexerResponse(new IndexerRequest(sapphireRequest), sapphireResponse));

            sapphireReleases.Should().HaveCount(1);
            sapphireReleases[0].Guid.Should().Be("IA-pokemon-sapphire-usa-europe");
            sapphireReleases[0].Origin.Should().NotContain("fav-");
            sapphireReleases[0].Container.Should().Be("ZIP");
        }

        [Test]
        public void should_separate_single_game_fallback_queries_into_tiered_requests_and_strip_colon()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
            };
            var generator = new InternetArchiveRequestGenerator { Settings = settings };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "Nintendo DS", TitleSlug = "nds" },
                Episodes = new List<Game> { new Game { Title = "Pokemon: Diamond Version" } },
                InteractiveSearch = false
            };

            var chain = generator.GetSearchRequests(criteria);

            // Non-interactive searches should place primary archive manifest, primary collection, and primary platform-scoped global search in Tier 0, with expanded fallback terms in Tier 1
            chain.Tiers.Should().BeGreaterThanOrEqualTo(2);
            var tier0 = chain.GetTier(0).SelectMany(p => p).Select(r => r.Url.FullUri).ToList();
            tier0.Should().Contain(u => u.Contains("/metadata/htgdb-gamepacks/files?search=Pokemon%20Diamond%20Version"));
            tier0.Should().Contain(u => u.Contains("/advancedsearch.php") && u.Contains("sort[]=downloads+desc"));
            var tier1 = chain.GetTier(1).SelectMany(p => p).Select(r => r.Url.FullUri).ToList();
            tier1.Should().Contain(u => u.Contains("Pokemon%20AND%20Diamond") && !u.Split('#')[0].Contains("Version"));
        }

        [Test]
        public void should_skip_loose_disc_tracks_and_standalone_cue_sheets_while_preserving_complete_disc_releases_and_cartridge_bin_roms()
        {
            var settings = new InternetArchiveIndexerSettings { BaseUrl = "https://archive.org" };
            var parser = new InternetArchiveParser(settings);

            var segaCdMetadataJson = @"{
                ""result"": [
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan) (Track 01).bin"", ""size"": ""5242880"", ""format"": ""Binary"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan) (Track 02).bin"", ""size"": ""10485760"", ""format"": ""Binary"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan).cue"", ""size"": ""2048"", ""format"": ""Cue Sheet"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan).gdi"", ""size"": ""1024"", ""format"": ""Text"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan).bin"", ""size"": ""314572800"", ""format"": ""Binary"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan).chd"", ""size"": ""209715200"", ""format"": ""CHD"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan).7z"", ""size"": ""205000000"", ""format"": ""7z"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan).zip"", ""size"": ""215000000"", ""format"": ""ZIP"" },
                    { ""name"": ""Mahou no Shoujo - Silky Lip (Japan).iso"", ""size"": ""300000000"", ""format"": ""ISO"" }
                ]
            }";

            var segaCdRequest = new HttpRequest("https://archive.org/metadata/redump_segacd/files?search=Silky%20Lip#_platform=segacd&_platformName=Sega%20CD");
            var segaCdResponse = new HttpResponse(segaCdRequest, new HttpHeader(), segaCdMetadataJson);
            var segaCdReleases = parser.ParseResponse(new IndexerResponse(new IndexerRequest(segaCdRequest), segaCdResponse));

            segaCdReleases.Select(r => r.Title).Should().BeEquivalentTo(new[]
            {
                "Mahou no Shoujo - Silky Lip (Japan).chd",
                "Mahou no Shoujo - Silky Lip (Japan).7z",
                "Mahou no Shoujo - Silky Lip (Japan).zip",
                "Mahou no Shoujo - Silky Lip (Japan).iso"
            });

            var genesisMetadataJson = @"{
                ""result"": [
                    { ""name"": ""Sonic the Hedgehog (USA).bin"", ""size"": ""524288"", ""format"": ""Binary"" }
                ]
            }";

            var genesisRequest = new HttpRequest("https://archive.org/metadata/no_intro_genesis/files?search=Sonic%20the%20Hedgehog#_platform=genesis&_platformName=Sega%20Genesis");
            var genesisResponse = new HttpResponse(genesisRequest, new HttpHeader(), genesisMetadataJson);
            var genesisReleases = parser.ParseResponse(new IndexerResponse(new IndexerRequest(genesisRequest), genesisResponse));

            genesisReleases.Should().ContainSingle()
                .Which.Title.Should().Be("Sonic the Hedgehog (USA).bin");
        }

        [Test]
        public void should_reject_unscoped_non_platform_items_and_scripts_during_single_game_search()
        {
            var settings = new InternetArchiveIndexerSettings { BaseUrl = "https://archive.org" };
            var parser = new InternetArchiveParser(settings);

            var gx4000Json = @"{
                ""response"": {
                    ""numFound"": 4,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""arcade_stinger"",
                            ""title"": ""Stinger"",
                            ""mediatype"": ""software"",
                            ""collection"": [""internetarcade"", ""softwarelibrary""],
                            ""item_size"": 85000
                        },
                        {
                            ""identifier"": ""gx4000-stinger"",
                            ""title"": ""Stinger (Europe)"",
                            ""mediatype"": ""software"",
                            ""subject"": [""Amstrad GX4000""],
                            ""item_size"": 131072
                        },
                        {
                            ""identifier"": ""wilbur-ttt-shuriken"",
                            ""title"": ""[Wilbur TTT] Shuriken"",
                            ""mediatype"": ""data"",
                            ""item_size"": 12000
                        },
                        {
                            ""identifier"": ""amstrad-gx4000-tenebra"",
                            ""title"": ""Tenebra"",
                            ""mediatype"": ""software"",
                            ""collection"": [""roms""],
                            ""item_size"": 892000
                        }
                    ]
                }
            }";

            var gxStingerReq = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=gx4000&_platformName=Amstrad%20GX4000&_searchTerm=Stinger");
            var gxStingerReleases = parser.ParseResponse(new IndexerResponse(new IndexerRequest(gxStingerReq), new HttpResponse(gxStingerReq, new HttpHeader(), gx4000Json)));
            gxStingerReleases.Should().ContainSingle().Which.Guid.Should().Be("IA-gx4000-stinger");

            var gxTenebraReq = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=gx4000&_platformName=Amstrad%20GX4000&_searchTerm=Tenebra");
            var gxTenebraReleases = parser.ParseResponse(new IndexerResponse(new IndexerRequest(gxTenebraReq), new HttpResponse(gxTenebraReq, new HttpHeader(), gx4000Json)));
            gxTenebraReleases.Should().ContainSingle().Which.Guid.Should().Be("IA-amstrad-gx4000-tenebra");

            var arduboyJson = @"{
                ""response"": {
                    ""numFound"": 4,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""random-yumyum-py"",
                            ""title"": ""yumyum.py"",
                            ""mediatype"": ""data"",
                            ""subject"": [""Arduboy""],
                            ""item_size"": 1500
                        },
                        {
                            ""identifier"": ""web-whg-dir"",
                            ""title"": ""/whg"",
                            ""mediatype"": ""data"",
                            ""subject"": [""Arduboy""],
                            ""item_size"": 4000
                        },
                        {
                            ""identifier"": ""generic-waternet"",
                            ""title"": ""Waternet"",
                            ""mediatype"": ""software"",
                            ""item_size"": 5000
                        },
                        {
                            ""identifier"": ""arduboy-yatzy"",
                            ""title"": ""Yatzy"",
                            ""mediatype"": ""software"",
                            ""subject"": [""Arduboy"", ""Homebrew""],
                            ""item_size"": 32768
                        }
                    ]
                }
            }";

            var yumReq = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=arduboy&_platformName=Arduboy&_searchTerm=YUM%20YUM");
            parser.ParseResponse(new IndexerResponse(new IndexerRequest(yumReq), new HttpResponse(yumReq, new HttpHeader(), arduboyJson))).Should().BeEmpty();

            var whgReq = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=arduboy&_platformName=Arduboy&_searchTerm=WHG");
            parser.ParseResponse(new IndexerResponse(new IndexerRequest(whgReq), new HttpResponse(whgReq, new HttpHeader(), arduboyJson))).Should().BeEmpty();

            var waternetReq = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=arduboy&_platformName=Arduboy&_searchTerm=Waternet");
            parser.ParseResponse(new IndexerResponse(new IndexerRequest(waternetReq), new HttpResponse(waternetReq, new HttpHeader(), arduboyJson))).Should().BeEmpty();

            var yatzyReq = new HttpRequest("https://archive.org/advancedsearch.php?q=test#_platform=arduboy&_platformName=Arduboy&_searchTerm=Yatzy");
            parser.ParseResponse(new IndexerResponse(new IndexerRequest(yatzyReq), new HttpResponse(yatzyReq, new HttpHeader(), arduboyJson)))
                .Should().ContainSingle().Which.Guid.Should().Be("IA-arduboy-yatzy");
        }

        [Test]
        public void should_not_emit_unscoped_global_fallback_for_automated_single_game_search_when_platform_is_known()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/htgdb-gamepacks" }
            };
            var generator = new InternetArchiveRequestGenerator { Settings = settings };

            var gxCriteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "Amstrad GX4000", TitleSlug = "amstrad-gx4000" },
                Episodes = new List<Game> { new Game { Title = "Stinger" } },
                InteractiveSearch = false
            };

            var gxUrls = generator.GetSearchRequests(gxCriteria).GetAllTiers().SelectMany(t => t).Select(r => Uri.UnescapeDataString(r.Url.FullUri)).ToList();
            gxUrls.Where(u => u.Contains("advancedsearch.php") && !u.Contains("htgdb-gamepacks"))
                .Should().NotBeEmpty()
                .And.OnlyContain(u => u.Contains("gx4000") || u.Contains("Amstrad GX4000"));

            var arduboyCriteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "Arduboy", TitleSlug = "arduboy" },
                Episodes = new List<Game> { new Game { Title = "Yatzy" } },
                InteractiveSearch = false
            };

            var arduboyUrls = generator.GetSearchRequests(arduboyCriteria).GetAllTiers().SelectMany(t => t).Select(r => Uri.UnescapeDataString(r.Url.FullUri)).ToList();
            arduboyUrls.Where(u => u.Contains("advancedsearch.php") && !u.Contains("htgdb-gamepacks"))
                .Should().NotBeEmpty()
                .And.OnlyContain(u => u.Contains("arduboy") || u.Contains("Arduboy"));
        }

        [Test]
        public void should_exclude_bios_files_from_metadata_file_results()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "https://archive.org/details/chd_segacd" }
            };

            var parser = new InternetArchiveParser(settings);
            var metadataJson = @"{
                ""result"": [
                    { ""name"": ""cd_bios.rom"", ""size"": ""131072"", ""format"": ""Unknown"" },
                    { ""name"": ""bios_CD_U.bin"", ""size"": ""131072"", ""format"": ""Unknown"" },
                    { ""name"": ""Burai - Hachigyoku no Yuushi Densetsu (Japan).chd"", ""size"": ""350000000"", ""format"": ""CHD"" }
                ]
            }";

            var request = new HttpRequest("https://archive.org/metadata/chd_segacd/files#_platform=segacd&_platformName=Sega%20CD");
            var response = new HttpResponse(request, new HttpHeader(), metadataJson);
            var indexerResponse = new IndexerResponse(new IndexerRequest(request), response);

            var releases = parser.ParseResponse(indexerResponse);

            releases.Should().ContainSingle();
            releases[0].Title.Should().Be("Burai - Hachigyoku no Yuushi Densetsu (Japan).chd");
        }

        [Test]
        public async Task should_cache_metadata_files_manifest_across_single_game_searches()
        {
            Subject.Definition = new IndexerDefinition
            {
                Id = 99,
                Name = "InternetArchive",
                Settings = new InternetArchiveIndexerSettings
                {
                    BaseUrl = "https://archive.org",
                    PrimaryArchiveUrls = new[] { "https://archive.org/details/snes_no_intro_cache_test" }
                }
            };

            var metadataJson = @"{
                ""result"": [
                    { ""name"": ""Super Mario World (USA).sfc"", ""size"": ""524288"", ""format"": ""Unknown"" },
                    { ""name"": ""Chrono Trigger (USA).sfc"", ""size"": ""4194304"", ""format"": ""Unknown"" }
                ]
            }";

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/snes_no_intro_cache_test/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), metadataJson));

            var snes = new Platform { Id = 1, Title = "Super Nintendo Entertainment System", TitleSlug = "snes" };

            var first = await Subject.Fetch(new SingleEpisodeSearchCriteria
            {
                Series = snes,
                Episodes = new List<Game> { new Game { Id = 1, Title = "Super Mario World" } }
            });

            var second = await Subject.Fetch(new SingleEpisodeSearchCriteria
            {
                Series = snes,
                Episodes = new List<Game> { new Game { Id = 2, Title = "Chrono Trigger" } }
            });

            first.Should().ContainSingle(r => r.Title == "Super Mario World (USA).sfc");
            second.Should().ContainSingle(r => r.Title == "Chrono Trigger (USA).sfc");

            Mocker.GetMock<IHttpClient>()
                .Verify(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/snes_no_intro_cache_test/files"))), Times.Once());
        }

        [Test]
        public async Task should_resolve_collection_compress_url_to_direct_archive_and_filter_incompatible()
        {
            Subject.Definition = new IndexerDefinition
            {
                Id = 98,
                Name = "InternetArchive",
                Settings = new InternetArchiveIndexerSettings
                {
                    BaseUrl = "https://archive.org",
                    PrimaryArchiveUrls = Array.Empty<string>(),
                    Collections = Array.Empty<string>()
                }
            };

            var searchJson = @"{
                ""response"": {
                    ""numFound"": 2,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""snes_pack_direct"",
                            ""title"": ""Super Nintendo No-Intro Collection"",
                            ""mediatype"": ""software"",
                            ""collection"": [""no-intro_romsets""],
                            ""item_size"": 1000000
                        },
                        {
                            ""identifier"": ""ps2_wrong_platform"",
                            ""title"": ""PlayStation 2 Redump Collection"",
                            ""mediatype"": ""software"",
                            ""collection"": [""redump""],
                            ""item_size"": 2000000
                        }
                    ]
                }
            }";

            var snesManifest = @"{
                ""result"": [
                    { ""name"": ""SNES_No_Intro_2025.zip"", ""size"": ""524288000"", ""format"": ""ZIP"" }
                ]
            }";

            var ps2Manifest = @"{
                ""result"": [
                    { ""name"": ""PS2_Redump_ISO.7z"", ""size"": ""999999999"", ""format"": ""7z"" }
                ]
            }";

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/advancedsearch.php"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), searchJson));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/snes_pack_direct/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), snesManifest));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/ps2_wrong_platform/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), ps2Manifest));

            var releases = await Subject.Fetch(new SeasonSearchCriteria
            {
                Series = new Platform { Id = 1, Title = "Super Nintendo Entertainment System", TitleSlug = "snes" },
                IsPlatformCollectionSearch = true,
                SceneTitles = new List<string> { "Super Nintendo no-intro" }
            });

            releases.Should().ContainSingle();
            releases[0].DownloadUrl.Should().Be("https://archive.org/download/snes_pack_direct/SNES_No_Intro_2025.zip");
            releases[0].Size.Should().Be(524288000);
        }

        [Test]
        public async Task should_skip_single_game_item_when_manifest_has_only_incompatible_payload_files()
        {
            ((InternetArchiveIndexerSettings)Subject.Definition.Settings).Collections = Array.Empty<string>();

            var searchJson = @"{
                ""response"": {
                    ""numFound"": 2,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""centipede_wrong_atari"",
                            ""title"": ""Centipede (Game Boy)"",
                            ""mediatype"": ""software"",
                            ""item_size"": 16384
                        },
                        {
                            ""identifier"": ""centipede_valid_gb"",
                            ""title"": ""Centipede (USA, Europe) Game Boy"",
                            ""mediatype"": ""software"",
                            ""item_size"": 65536
                        }
                    ]
                }
            }";

            var wrongManifest = @"{
                ""result"": [
                    { ""name"": ""centipede_wrong_atari_meta.xml"", ""size"": ""1024"", ""format"": ""Metadata"" },
                    { ""name"": ""Centipede_1982.atr"", ""size"": ""8720"", ""format"": ""Unknown"" }
                ]
            }";

            var validManifest = @"{
                ""result"": [
                    { ""name"": ""centipede_valid_gb_meta.xml"", ""size"": ""1024"", ""format"": ""Metadata"" },
                    { ""name"": ""Centipede (USA, Europe).gb"", ""size"": ""65536"", ""format"": ""Unknown"" }
                ]
            }";

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/advancedsearch.php"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), searchJson));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/centipede_wrong_atari/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), wrongManifest));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/centipede_valid_gb/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), validManifest));

            var releases = await Subject.Fetch(new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Id = 1, Title = "Nintendo Game Boy", TitleSlug = "gb" },
                Episodes = new List<Game> { new Game { Title = "Centipede" } }
            });

            releases.Should().ContainSingle();
            releases[0].DownloadUrl.Should().Be("https://archive.org/download/centipede_valid_gb/Centipede%20%28USA%2C%20Europe%29.gb");
        }

        [Test]
        public void should_filter_incompatible_single_platform_primary_archives_from_search_requests()
        {
            var settings = new InternetArchiveIndexerSettings
            {
                BaseUrl = "https://archive.org",
                PrimaryArchiveUrls = new[] { "htgdb-gamepacks", "Atari_Jaguar_CD", "ni-roms" }
            };

            var generator = new InternetArchiveRequestGenerator { Settings = settings };
            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Id = 1, Title = "Nintendo Game Boy", TitleSlug = "gb" },
                Episodes = new List<Game> { new Game { Title = "Centipede" } }
            };

            var uris = generator.GetSearchRequests(criteria).GetAllTiers().SelectMany(x => x).Select(r => r.HttpRequest.Url.FullUri).ToList();

            uris.Should().Contain(u => u.Contains("htgdb-gamepacks"));
            uris.Should().Contain(u => u.Contains("ni-roms"));
            uris.Should().NotContain(u => u.Contains("Atari_Jaguar_CD"));
        }

        [Test]
        public async Task should_keep_compress_url_when_disc_item_contains_only_loose_cue_bin_and_ibg_files()
        {
            ((InternetArchiveIndexerSettings)Subject.Definition.Settings).Collections = Array.Empty<string>();

            var searchJson = @"{
                ""response"": {
                    ""numFound"": 1,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""Killing_Time_1996_Studio_3DO_US"",
                            ""title"": ""Killing Time (1996)(Studio 3DO)(US)"",
                            ""mediatype"": ""software"",
                            ""item_size"": 650000000
                        }
                    ]
                }
            }";

            var manifestJson = @"{
                ""result"": [
                    { ""name"": ""Killing Time (1996)(Studio 3DO)(US).cue"", ""size"": ""120"", ""format"": ""Unknown"" },
                    { ""name"": ""Killing Time (1996)(Studio 3DO)(US).ibg"", ""size"": ""12288"", ""format"": ""Unknown"" },
                    { ""name"": ""Killing Time (1996)(Studio 3DO)(US).bin"", ""size"": ""649000000"", ""format"": ""Unknown"" }
                ]
            }";

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/advancedsearch.php"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), searchJson));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/Killing_Time_1996_Studio_3DO_US/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), manifestJson));

            var releases = await Subject.Fetch(new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Id = 1, Title = "3DO Interactive Multiplayer", TitleSlug = "3do" },
                Episodes = new List<Game> { new Game { Title = "Killing Time" } }
            });

            releases.Should().ContainSingle();
            releases[0].DownloadUrl.Should().Be("https://archive.org/compress/Killing_Time_1996_Studio_3DO_US");
        }

        [Test]
        public async Task should_prefer_self_contained_chd_over_loose_cue_bin_and_ibg_files()
        {
            ((InternetArchiveIndexerSettings)Subject.Definition.Settings).Collections = Array.Empty<string>();

            var searchJson = @"{
                ""response"": {
                    ""numFound"": 1,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""Total_Eclipse_3DO"",
                            ""title"": ""Total Eclipse (3DO)"",
                            ""mediatype"": ""software"",
                            ""item_size"": 700000000
                        }
                    ]
                }
            }";

            var manifestJson = @"{
                ""result"": [
                    { ""name"": ""Total Eclipse (USA).cue"", ""size"": ""120"", ""format"": ""Unknown"" },
                    { ""name"": ""Total Eclipse (USA).ibg"", ""size"": ""12288"", ""format"": ""Unknown"" },
                    { ""name"": ""Total Eclipse (USA).bin"", ""size"": ""400000000"", ""format"": ""Unknown"" },
                    { ""name"": ""Total Eclipse (USA).chd"", ""size"": ""300000000"", ""format"": ""Unknown"" }
                ]
            }";

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/advancedsearch.php"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), searchJson));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/Total_Eclipse_3DO/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), manifestJson));

            var releases = await Subject.Fetch(new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Id = 1, Title = "3DO Interactive Multiplayer", TitleSlug = "3do" },
                Episodes = new List<Game> { new Game { Title = "Total Eclipse" } }
            });

            releases.Should().ContainSingle();
            releases[0].DownloadUrl.Should().Be("https://archive.org/download/Total_Eclipse_3DO/Total%20Eclipse%20%28USA%29.chd");
        }

        [Test]
        public async Task should_populate_manifest_hashes_only_for_uncompressed_direct_files()
        {
            ((InternetArchiveIndexerSettings)Subject.Definition.Settings).Collections = Array.Empty<string>();

            var searchJson = @"{
                ""response"": {
                    ""numFound"": 2,
                    ""start"": 0,
                    ""docs"": [
                        {
                            ""identifier"": ""aladdin_raw_gba"",
                            ""title"": ""Aladdin (Gameboy Advance)"",
                            ""mediatype"": ""software"",
                            ""item_size"": 4194304
                        },
                        {
                            ""identifier"": ""aladdin_zip_gba"",
                            ""title"": ""Aladdin (GBA Zip)"",
                            ""mediatype"": ""software"",
                            ""item_size"": 2097152
                        }
                    ]
                }
            }";

            var rawManifest = @"{
                ""result"": [
                    { ""name"": ""Aladdin (USA).gba"", ""size"": ""4194304"", ""sha1"": ""1111111111111111111111111111111111111111"", ""crc32"": ""aabbccdd"", ""md5"": ""22222222222222222222222222222222"" }
                ]
            }";

            var zipManifest = @"{
                ""result"": [
                    { ""name"": ""Aladdin (USA).zip"", ""size"": ""2097152"", ""sha1"": ""9999999999999999999999999999999999999999"", ""crc32"": ""11223344"", ""md5"": ""88888888888888888888888888888888"" }
                ]
            }";

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/advancedsearch.php"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), searchJson));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/aladdin_raw_gba/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), rawManifest));

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Url.ToString().Contains("/metadata/aladdin_zip_gba/files"))))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), zipManifest));

            var releases = await Subject.Fetch(new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Id = 1, Title = "Nintendo Game Boy Advance", TitleSlug = "gba" },
                Episodes = new List<Game> { new Game { Title = "Aladdin" } }
            });

            releases.Should().HaveCount(2);
            var rawRelease = releases.Single(r => r.Guid == "IA-aladdin_raw_gba");
            rawRelease.ManifestSha1.Should().Be("1111111111111111111111111111111111111111");
            rawRelease.ManifestCrc32.Should().Be("aabbccdd");
            rawRelease.ManifestMd5.Should().Be("22222222222222222222222222222222");

            var zipRelease = releases.Single(r => r.Guid == "IA-aladdin_zip_gba");
            zipRelease.ManifestSha1.Should().BeNull();
            zipRelease.ManifestCrc32.Should().BeNull();
            zipRelease.ManifestMd5.Should().BeNull();
        }
    }
}
