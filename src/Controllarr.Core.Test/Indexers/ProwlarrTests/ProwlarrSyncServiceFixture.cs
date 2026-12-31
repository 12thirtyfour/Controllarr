using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Indexers;
using Controllarr.Core.Indexers.Newznab;
using Controllarr.Core.Indexers.Prowlarr;
using Controllarr.Core.Indexers.Torznab;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;

namespace Controllarr.Core.Test.Indexers.ProwlarrTests
{
    [TestFixture]
    public class ProwlarrSyncServiceFixture
    {
        private Mock<IHttpClient> _httpClient;
        private Mock<IConfigService> _configService;
        private Mock<IIndexerRepository> _indexerRepository;
        private ProwlarrSyncService _subject;

        [SetUp]
        public void SetUp()
        {
            _httpClient = new Mock<IHttpClient>();
            _configService = new Mock<IConfigService>();
            _indexerRepository = new Mock<IIndexerRepository>();
            _indexerRepository.Setup(r => r.All()).Returns(new List<IndexerDefinition>());
            _subject = new ProwlarrSyncService(
                _httpClient.Object,
                _configService.Object,
                _indexerRepository.Object,
                LogManager.GetCurrentClassLogger());
        }

        [Test]
        public void should_test_prowlarr_connection_and_report_version_and_count()
        {
            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/system/status"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), @"{""appName"":""Prowlarr"",""version"":""1.24.0""}"));

            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/indexer"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), @"[{""id"":1,""name"":""NZBgeek"",""protocol"":""usenet""},{""id"":2,""name"":""Nyaa"",""protocol"":""torrent""}]"));

            var result = _subject.TestConnection("http://localhost:9696/", "test-key");

            result.Success.Should().BeTrue();
            result.AppName.Should().Be("Prowlarr");
            result.Version.Should().Be("1.24.0");
            result.IndexerCount.Should().Be(2);
        }

        [Test]
        public void should_sync_usenet_as_newznab_and_torrent_as_torznab_with_console_categories()
        {
            const string remoteJson = @"[
                {
                    ""id"": 3,
                    ""name"": ""NZBgeek"",
                    ""protocol"": ""usenet"",
                    ""enable"": true,
                    ""supportsRss"": true,
                    ""supportsSearch"": true,
                    ""priority"": 20,
                    ""capabilities"": { ""categories"": [{ ""id"": 1000, ""subCategories"": [{ ""id"": 1010 }] }] }
                },
                {
                    ""id"": 7,
                    ""name"": ""1337x"",
                    ""protocol"": ""torrent"",
                    ""enable"": true,
                    ""supportsRss"": true,
                    ""supportsSearch"": true,
                    ""priority"": 30,
                    ""capabilities"": { ""categories"": [{ ""id"": 1030 }] }
                }
            ]";

            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/indexer"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), remoteJson));

            var inserted = new List<IndexerDefinition>();
            _indexerRepository.Setup(r => r.Insert(It.IsAny<IndexerDefinition>()))
                .Callback<IndexerDefinition>(d => inserted.Add(d))
                .Returns<IndexerDefinition>(d => d);

            var result = _subject.SyncIndexers(new ProwlarrSyncRequestModel
            {
                Url = "http://localhost:9696",
                ApiKey = "secret",
                SyncUsenet = true,
                SyncTorrent = true
            });

            result.Success.Should().BeTrue();
            result.AddedCount.Should().Be(2);
            result.UpdatedCount.Should().Be(0);

            inserted.Should().HaveCount(2);
            var usenet = inserted.Single(i => i.Implementation == "Newznab");
            usenet.Name.Should().Be("NZBgeek (Prowlarr)");
            ((NewznabSettings)usenet.Settings).BaseUrl.Should().Be("http://localhost:9696/3");
            ((NewznabSettings)usenet.Settings).Categories.Should().BeEquivalentTo(new[] { 1000, 1010 });

            var torrent = inserted.Single(i => i.Implementation == "Torznab");
            torrent.Name.Should().Be("1337x (Prowlarr)");
            ((TorznabSettings)torrent.Settings).BaseUrl.Should().Be("http://localhost:9696/7");
            ((TorznabSettings)torrent.Settings).Categories.Should().BeEquivalentTo(new[] { 1030 });
        }

        [Test]
        public void should_update_existing_synced_indexers_without_duplicating()
        {
            const string remoteJson = @"[{""id"":3,""name"":""NZBgeek"",""protocol"":""usenet"",""enable"":true,""supportsRss"":true,""supportsSearch"":true,""priority"":15,""capabilities"":{""categories"":[{""id"":1000}]}}]";

            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/indexer"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), remoteJson));

            var existing = new IndexerDefinition
            {
                Id = 42,
                Name = "Old Name",
                Implementation = "Newznab",
                ConfigContract = nameof(NewznabSettings),
                Protocol = DownloadProtocol.Usenet,
                Settings = new NewznabSettings { BaseUrl = "http://localhost:9696/3", ApiKey = "old-key" }
            };
            _indexerRepository.Setup(r => r.All()).Returns(new List<IndexerDefinition> { existing });

            var result = _subject.SyncIndexers(new ProwlarrSyncRequestModel
            {
                Url = "http://localhost:9696",
                ApiKey = "new-key",
                SyncUsenet = true,
                SyncTorrent = true
            });

            result.Success.Should().BeTrue();
            result.AddedCount.Should().Be(0);
            result.UpdatedCount.Should().Be(1);
            _indexerRepository.Verify(r => r.Update(It.Is<IndexerDefinition>(d => d.Id == 42 && d.Name == "NZBgeek (Prowlarr)")), Times.Once);
            _indexerRepository.Verify(r => r.Insert(It.IsAny<IndexerDefinition>()), Times.Never);
        }

        [Test]
        public void should_filter_out_non_console_indexers_when_only_game_categories_enabled()
        {
            const string remoteJson = @"[
                {""id"":1,""name"":""ConsoleTracker"",""protocol"":""torrent"",""enable"":true,""capabilities"":{""categories"":[{""id"":1040}]}},
                {""id"":2,""name"":""TvOnly"",""protocol"":""torrent"",""enable"":true,""capabilities"":{""categories"":[{""id"":5000}]}}
            ]";

            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/indexer"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), remoteJson));

            var result = _subject.SyncIndexers(new ProwlarrSyncRequestModel
            {
                Url = "http://localhost:9696",
                ApiKey = "secret",
                SyncUsenet = true,
                SyncTorrent = true,
                OnlyGameCategories = true
            });

            result.Success.Should().BeTrue();
            result.AddedCount.Should().Be(1);
            result.SkippedCount.Should().Be(1);
            _indexerRepository.Verify(r => r.Insert(It.Is<IndexerDefinition>(d => d.Name == "ConsoleTracker (Prowlarr)")), Times.Once);
        }

        [Test]
        public void should_remove_stale_prowlarr_indexers_when_remove_stale_is_enabled()
        {
            const string remoteJson = @"[{""id"":1,""name"":""Active"",""protocol"":""usenet"",""enable"":true,""capabilities"":{""categories"":[{""id"":1000}]}}]";

            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/indexer"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), remoteJson));

            var stale = new IndexerDefinition
            {
                Id = 99,
                Name = "Removed (Prowlarr)",
                Implementation = "Torznab",
                Settings = new TorznabSettings { BaseUrl = "http://localhost:9696/999" }
            };
            var unrelated = new IndexerDefinition
            {
                Id = 100,
                Name = "Direct Newznab",
                Implementation = "Newznab",
                Settings = new NewznabSettings { BaseUrl = "https://api.nzbgeek.info" }
            };
            _indexerRepository.Setup(r => r.All()).Returns(new List<IndexerDefinition> { stale, unrelated });

            var result = _subject.SyncIndexers(new ProwlarrSyncRequestModel
            {
                Url = "http://localhost:9696",
                ApiKey = "secret",
                SyncUsenet = true,
                SyncTorrent = true,
                RemoveStaleIndexers = true
            });

            result.Success.Should().BeTrue();
            result.RemovedCount.Should().Be(1);
            _indexerRepository.Verify(r => r.Delete(99), Times.Once);
            _indexerRepository.Verify(r => r.Delete(100), Times.Never);
        }

        [Test]
        public void should_not_remove_unselected_prowlarr_indexer_when_remove_stale_is_enabled()
        {
            const string remoteJson = @"[
                {""id"":1,""name"":""Active"",""protocol"":""usenet"",""enable"":true,""capabilities"":{""categories"":[{""id"":1000}]}},
                {""id"":2,""name"":""Unselected"",""protocol"":""torrent"",""enable"":true,""capabilities"":{""categories"":[{""id"":1000}]}}
            ]";

            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/indexer"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), remoteJson));

            var unselectedExisting = new IndexerDefinition
            {
                Id = 50,
                Name = "Unselected (Prowlarr)",
                Implementation = "Torznab",
                Settings = new TorznabSettings { BaseUrl = "http://localhost:9696/2" }
            };
            _indexerRepository.Setup(r => r.All()).Returns(new List<IndexerDefinition> { unselectedExisting });

            var result = _subject.SyncIndexers(new ProwlarrSyncRequestModel
            {
                Url = "http://localhost:9696",
                ApiKey = "secret",
                SyncUsenet = true,
                SyncTorrent = true,
                SelectedIndexerIds = new List<int> { 1 },
                RemoveStaleIndexers = true
            });

            result.Success.Should().BeTrue();
            result.RemovedCount.Should().Be(0);
            _indexerRepository.Verify(r => r.Delete(50), Times.Never);
        }

        [Test]
        public void should_preserve_user_configured_settings_fields_during_sync_update()
        {
            const string remoteJson = @"[{""id"":7,""name"":""1337x"",""protocol"":""torrent"",""enable"":true,""supportsRss"":true,""supportsSearch"":true,""priority"":25,""capabilities"":{""categories"":[{""id"":1030}]}}]";

            _httpClient.Setup(h => h.Get(It.Is<HttpRequest>(r => r.Url.FullUri.EndsWith("/api/v1/indexer"))))
                .Returns((HttpRequest req) => new HttpResponse(req, new HttpHeader(), remoteJson));

            var existing = new IndexerDefinition
            {
                Id = 77,
                Name = "Old Name",
                Implementation = "Torznab",
                ConfigContract = nameof(TorznabSettings),
                Protocol = DownloadProtocol.Torrent,
                Settings = new TorznabSettings
                {
                    BaseUrl = "http://localhost:9696/7",
                    ApiKey = "old-key",
                    MinimumSeeders = 15,
                    FilterNonGameCategories = false,
                    AdditionalParameters = "&custom=1"
                }
            };
            _indexerRepository.Setup(r => r.All()).Returns(new List<IndexerDefinition> { existing });

            var result = _subject.SyncIndexers(new ProwlarrSyncRequestModel
            {
                Url = "http://localhost:9696",
                ApiKey = "new-key",
                SyncUsenet = true,
                SyncTorrent = true
            });

            result.Success.Should().BeTrue();
            result.UpdatedCount.Should().Be(1);
            var updatedSettings = (TorznabSettings)existing.Settings;
            updatedSettings.ApiKey.Should().Be("new-key");
            updatedSettings.MinimumSeeders.Should().Be(15);
            updatedSettings.FilterNonGameCategories.Should().BeFalse();
            updatedSettings.AdditionalParameters.Should().Be("&custom=1");
        }
    }
}
