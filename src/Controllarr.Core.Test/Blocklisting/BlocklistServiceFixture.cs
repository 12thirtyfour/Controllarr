using System;
using System.Collections.Generic;
using Controllarr.Core.Blocklisting;
using Controllarr.Core.Download;
using Controllarr.Core.Indexers;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Blocklisting
{
    [TestFixture]
    public class BlocklistServiceFixture : CoreTest<BlocklistService>
    {
        private DownloadFailedEvent _event;

        [SetUp]
        public void Setup()
        {
            _event = new DownloadFailedEvent
                     {
                         PlatformId = 12345,
                         GameIds = new List<int> { 1 },
                         Quality = new QualityModel(Quality.NoIntroVerified),
                         SourceTitle = "series.title.s01e01",
                         DownloadClient = "SabnzbdClient",
                         DownloadId = "Sabnzbd_nzo_2dfh73k"
                     };

            _event.Data.Add("publishedDate", DateTime.UtcNow.ToString("s") + "Z");
            _event.Data.Add("size", "1000");
            _event.Data.Add("indexer", "nzbs.org");
            _event.Data.Add("protocol", "1");
            _event.Data.Add("message", "Marked as failed");
        }

        [Test]
        public void should_add_to_repository()
        {
            Subject.Handle(_event);

            Mocker.GetMock<IBlocklistRepository>()
                .Verify(v => v.Insert(It.Is<Blocklist>(b => b.GameIds == _event.GameIds)), Times.Once());
        }

        [Test]
        public void should_add_to_repository_missing_size_and_protocol()
        {
            Subject.Handle(_event);

            _event.Data.Remove("size");
            _event.Data.Remove("protocol");

            Mocker.GetMock<IBlocklistRepository>()
                .Verify(v => v.Insert(It.Is<Blocklist>(b => b.GameIds == _event.GameIds)), Times.Once());
        }

        [Test]
        public void should_detect_blocklisted_http_release_even_when_publish_date_differs_if_size_matches()
        {
            var blocklisted = new Blocklist
            {
                PlatformId = 10,
                SourceTitle = "Super Mario Bros. 2 (Japan).fds",
                Indexer = "Internet Archive",
                Protocol = DownloadProtocol.Http,
                Size = 131000,
                PublishedDate = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            };

            Mocker.GetMock<IBlocklistRepository>()
                .Setup(v => v.BlocklistedByTitle(10, "Super Mario Bros. 2 (Japan).fds"))
                .Returns(new List<Blocklist> { blocklisted });

            var release = new ReleaseInfo
            {
                Title = "Super Mario Bros. 2 (Japan).fds",
                Indexer = "Internet Archive",
                DownloadProtocol = DownloadProtocol.Http,
                Size = 131000,
                PublishDate = DateTime.UtcNow
            };

            Subject.Blocklisted(10, release).Should().BeTrue();
        }

        [Test]
        public void should_not_treat_different_sized_http_release_with_different_date_as_blocklisted()
        {
            var blocklisted = new Blocklist
            {
                PlatformId = 10,
                SourceTitle = "Super Mario Bros. 2 (Japan).fds",
                Indexer = "Internet Archive",
                Protocol = DownloadProtocol.Http,
                Size = 131000,
                PublishedDate = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            };

            Mocker.GetMock<IBlocklistRepository>()
                .Setup(v => v.BlocklistedByTitle(10, "Super Mario Bros. 2 (Japan).fds"))
                .Returns(new List<Blocklist> { blocklisted });

            var release = new ReleaseInfo
            {
                Title = "Super Mario Bros. 2 (Japan).fds",
                Indexer = "Internet Archive",
                DownloadProtocol = DownloadProtocol.Http,
                Size = 65500,
                PublishDate = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)
            };

            Subject.Blocklisted(10, release).Should().BeFalse();
        }

        [Test]
        public void should_detect_blocklisted_usenet_release_by_title_size_and_indexer()
        {
            var blocklisted = new Blocklist
            {
                PlatformId = 10,
                SourceTitle = "Super.Mario.Bros.2.JPN.FDS-GROUP",
                Indexer = "NZBgeek",
                Protocol = DownloadProtocol.Usenet,
                Size = 131000,
                PublishedDate = new DateTime(2025, 1, 1, 12, 0, 0, DateTimeKind.Local)
            };

            Mocker.GetMock<IBlocklistRepository>()
                .Setup(v => v.BlocklistedByTitle(10, "Super.Mario.Bros.2.JPN.FDS-GROUP"))
                .Returns(new List<Blocklist> { blocklisted });

            var release = new ReleaseInfo
            {
                Title = "Super.Mario.Bros.2.JPN.FDS-GROUP",
                Indexer = "NZBgeek",
                DownloadProtocol = DownloadProtocol.Usenet,
                Size = 131000,
                PublishDate = new DateTime(2025, 1, 1, 12, 0, 0, DateTimeKind.Utc)
            };

            Subject.Blocklisted(10, release).Should().BeTrue();
        }

        [Test]
        public void should_not_blocklist_when_skip_blocklist_is_true()
        {
            var downloadFailedEvent = new Controllarr.Core.Download.DownloadFailedEvent
            {
                PlatformId = 10,
                GameIds = new List<int> { 1 },
                SourceTitle = "Duplicate.Game.ROM",
                SkipBlocklist = true,
                Data = new Dictionary<string, string>
                {
                    { "size", "65500" },
                    { "protocol", ((int)DownloadProtocol.Http).ToString() }
                }
            };

            Subject.Handle(downloadFailedEvent);

            Mocker.GetMock<IBlocklistRepository>()
                .Verify(v => v.Insert(It.IsAny<Blocklist>()), Times.Never());
        }

        [Test]
        public void should_blocklist_when_skip_blocklist_is_false()
        {
            var downloadFailedEvent = new Controllarr.Core.Download.DownloadFailedEvent
            {
                PlatformId = 10,
                GameIds = new List<int> { 1 },
                SourceTitle = "Bad.Game.ROM",
                SkipBlocklist = false,
                Data = new Dictionary<string, string>
                {
                    { "size", "65500" },
                    { "protocol", ((int)DownloadProtocol.Http).ToString() }
                }
            };

            Subject.Handle(downloadFailedEvent);

            Mocker.GetMock<IBlocklistRepository>()
                .Verify(v => v.Insert(It.Is<Blocklist>(b => b.SourceTitle == "Bad.Game.ROM")), Times.Once());
        }

        [Test]
        public void should_detect_blocklisted_usenet_release_across_different_indexers()
        {
            var blocklisted = new Blocklist
            {
                PlatformId = 10,
                SourceTitle = "Grand Theft Auto San Andreas-USA-XBOXDVD-DAGGER",
                Indexer = "NZBgeek",
                Protocol = DownloadProtocol.Usenet,
                Size = 4000000000,
                PublishedDate = new DateTime(2026, 12, 25, 6, 41, 0, DateTimeKind.Utc)
            };

            Mocker.GetMock<IBlocklistRepository>()
                .Setup(v => v.BlocklistedByTitle(10, "Grand Theft Auto San Andreas-USA-XBOXDVD-DAGGER"))
                .Returns(new List<Blocklist> { blocklisted });

            var releaseFromAnotherIndexer = new ReleaseInfo
            {
                Title = "Grand Theft Auto San Andreas-USA-XBOXDVD-DAGGER",
                Indexer = "DrunkenSlug",
                DownloadProtocol = DownloadProtocol.Usenet,
                Size = 4000000000,
                PublishDate = new DateTime(2026, 12, 25, 6, 42, 0, DateTimeKind.Utc)
            };

            Subject.Blocklisted(10, releaseFromAnotherIndexer).Should().BeTrue();
        }

        [Test]
        public void should_handle_null_data_and_fallback_to_tracked_download_protocol()
        {
            var downloadFailedEvent = new DownloadFailedEvent
            {
                PlatformId = 10,
                GameIds = new List<int> { 1 },
                SourceTitle = "Bad.Game.ROM",
                Data = null,
                TrackedDownload = new Controllarr.Core.Download.TrackedDownloads.TrackedDownload
                {
                    Protocol = DownloadProtocol.Http,
                    DownloadItem = new DownloadClientItem { DownloadId = "ia-1" }
                }
            };

            Subject.Handle(downloadFailedEvent);

            Mocker.GetMock<IBlocklistRepository>()
                .Verify(
                    v => v.Insert(It.Is<Blocklist>(b =>
                        b.SourceTitle == "Bad.Game.ROM" &&
                        b.Size == 0 &&
                        b.Protocol == DownloadProtocol.Http)),
                    Times.Once());
        }

        [Test]
        public void should_handle_non_numeric_size_and_protocol_without_throwing()
        {
            _event.Data["size"] = "not-a-number";
            _event.Data["protocol"] = "invalid-protocol";

            Subject.Handle(_event);

            Mocker.GetMock<IBlocklistRepository>()
                .Verify(
                    v => v.Insert(It.Is<Blocklist>(b =>
                        b.Size == 0 &&
                        b.Protocol == DownloadProtocol.Unknown)),
                    Times.Once());
        }
    }
}
