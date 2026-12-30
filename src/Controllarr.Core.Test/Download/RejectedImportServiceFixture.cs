using System.Collections.Generic;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Download
{
    [TestFixture]
    public class RejectedImportServiceFixture : CoreTest<RejectedImportService>
    {
        [Test]
        public void should_fail_and_blocklist_when_rejection_is_duplicate_library_hash()
        {
            var trackedDownload = new TrackedDownload
            {
                DownloadItem = new DownloadClientItem
                {
                    Title = "Duplicate.Game.ROM",
                    DownloadId = "dl-123"
                },
                RemoteEpisode = new RemoteGame
                {
                    Release = new ReleaseInfo
                    {
                        IndexerId = 1,
                        Title = "Duplicate.Game.ROM"
                    }
                }
            };

            var importDecision = new ImportDecision(
                new LocalGame { Path = @"C:\Downloads\Duplicate.Game.nes" },
                new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "Matches already imported library file"));

            var importResult = new ImportResult(importDecision, "Matches already imported library file");

            var handled = Subject.Process(trackedDownload, importResult);

            handled.Should().BeTrue();
            trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            trackedDownload.SkipBlocklist.Should().BeFalse();
            trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
            trackedDownload.StatusMessages.Should().ContainSingle();
            trackedDownload.StatusMessages[0].Messages.Should().Contain("Matches already imported library file");
        }

        [Test]
        public void should_fail_download_when_rejection_is_archive_file()
        {
            var trackedDownload = new TrackedDownload
            {
                DownloadItem = new DownloadClientItem
                {
                    Title = "Corrupt.Game.Archive",
                    DownloadId = "dl-archive-1"
                },
                RemoteEpisode = new RemoteGame
                {
                    Release = new ReleaseInfo
                    {
                        IndexerId = 1,
                        Title = "Corrupt.Game.Archive"
                    }
                }
            };

            var importDecision = new ImportDecision(
                new LocalGame { Path = @"C:\Downloads\Corrupt.Game.rar" },
                new ImportRejection(ImportRejectionReason.ArchiveFile, "Failed to extract archive"));

            var importResult = new ImportResult(importDecision, "Failed to extract archive");

            var handled = Subject.Process(trackedDownload, importResult);

            handled.Should().BeTrue();
            trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
        }

        [Test]
        public void should_fail_download_when_rejection_is_hidden_region()
        {
            var trackedDownload = new TrackedDownload
            {
                DownloadItem = new DownloadClientItem
                {
                    Title = "Hidden.Region.ROM",
                    DownloadId = "dl-hidden-1"
                },
                RemoteEpisode = new RemoteGame
                {
                    Release = null
                }
            };

            var importDecision = new ImportDecision(
                new LocalGame { Path = @"C:\Downloads\Hidden.Region.sfc" },
                new ImportRejection(ImportRejectionReason.HiddenRegion, "Region is hidden in Collection Settings"));

            var importResult = new ImportResult(importDecision, "Region is hidden in Collection Settings");

            var handled = Subject.Process(trackedDownload, importResult);

            handled.Should().BeTrue();
            trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
        }

        [Test]
        public void should_fail_unverified_download_even_when_release_metadata_is_null()
        {
            var trackedDownload = new TrackedDownload
            {
                DownloadItem = new DownloadClientItem
                {
                    Title = "Unverified.Game.ROM",
                    DownloadId = "dl-unverified-1"
                },
                RemoteEpisode = new RemoteGame
                {
                    Release = null
                }
            };

            var importDecision = new ImportDecision(
                new LocalGame { Path = @"C:\Downloads\Unverified.Game.7z" },
                new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "No matching DAT hash"));

            var importResult = new ImportResult(importDecision, "No matching DAT hash");

            var handled = Subject.Process(trackedDownload, importResult);

            handled.Should().BeTrue();
            trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
        }

        [Test]
        public void should_fail_download_when_unverified_rom_hash_is_secondary_rejection()
        {
            var trackedDownload = new TrackedDownload
            {
                DownloadItem = new DownloadClientItem
                {
                    Title = "Mixed.Rejection.ROM",
                    DownloadId = "dl-unverified-2"
                },
                RemoteEpisode = new RemoteGame
                {
                    Release = new ReleaseInfo
                    {
                        IndexerId = 1,
                        Title = "Mixed.Rejection.ROM"
                    }
                }
            };

            var importDecision = new ImportDecision(
                new LocalGame { Path = @"C:\Downloads\Mixed.Rejection.cue" },
                new ImportRejection(ImportRejectionReason.GameAlreadyImported, "ROM file already imported"),
                new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM Hash: Checksum does not match any verified No-Intro, Redump, TOSEC, or HTGDB DAT entry."));

            var importResult = new ImportResult(importDecision, "ROM file already imported", "Unverified ROM Hash");

            var handled = Subject.Process(trackedDownload, importResult);

            handled.Should().BeTrue();
            trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
            trackedDownload.StatusMessages.Should().ContainSingle();
        }
    }
}
