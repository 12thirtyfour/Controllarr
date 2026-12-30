using System.Collections.Generic;
using Controllarr.Core.Dat;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class ManifestHashSpecificationFixture : CoreTest<ManifestHashSpecification>
    {
        private Platform _gbaPlatform;

        [SetUp]
        public void Setup()
        {
            _gbaPlatform = new Platform
            {
                Id = 10,
                Title = "Nintendo Game Boy Advance",
                TitleSlug = "gba"
            };

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(It.IsAny<int>()))
                .Returns(new List<RomFile>());

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new List<DatEntry>());
        }

        [Test]
        public void should_accept_release_without_manifest_hashes()
        {
            var remote = new RemoteGame
            {
                Series = _gbaPlatform,
                Release = new ReleaseInfo
                {
                    Title = "Golden Sun (USA).zip",
                    DownloadUrl = "https://archive.org/download/item/Golden%20Sun%20(USA).zip"
                }
            };

            var decision = Subject.IsSatisfiedBy(remote, null);

            decision.Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_when_manifest_hash_matches_existing_library_file_and_accept_after_delete_event()
        {
            const string existingSha1 = "1111111111111111111111111111111111111111";
            var existingFiles = new List<RomFile>
            {
                new RomFile { Id = 1, PlatformId = 10, RelativePath = "US/Aladdin.zip", ReleaseHash = existingSha1 }
            };

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(10))
                .Returns(existingFiles);

            var remote = new RemoteGame
            {
                Series = _gbaPlatform,
                Release = new ReleaseInfo
                {
                    Title = "Aladdin (Gameboy Advance)",
                    Origin = "Aladdin (USA).gba",
                    ManifestSha1 = existingSha1
                }
            };

            var rejected = Subject.IsSatisfiedBy(remote, null);
            rejected.Accepted.Should().BeFalse();
            rejected.Reason.Should().Be(DownloadRejectionReason.AlreadyImportedSameHash);

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(10))
                .Returns(new List<RomFile>());
            Subject.Handle(new RomFileDeletedEvent(existingFiles[0], DeleteMediaFileReason.Manual));

            var accepted = Subject.IsSatisfiedBy(remote, null);
            accepted.Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_unverified_raw_gba_manifest_hash_when_platform_has_hashed_dats()
        {
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("gba", _gbaPlatform.Title))
                .Returns(new List<DatEntry>
                {
                    new DatEntry { GameName = "Some Game (USA)", Sha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }
                });

            var remote = new RemoteGame
            {
                Series = _gbaPlatform,
                Release = new ReleaseInfo
                {
                    Title = "Pokemon Pinball Ruby & Sapphire",
                    Origin = "pokemonpinballrubysapphire.gba",
                    ManifestSha1 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                    IsDatVerifiedHash = false
                }
            };

            var decision = Subject.IsSatisfiedBy(remote, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.UnverifiedRomHash);
        }

        [Test]
        public void should_accept_headered_nes_and_chd_container_even_when_manifest_hash_not_in_dat()
        {
            var nesPlatform = new Platform { Id = 11, Title = "NES", TitleSlug = "nes" };
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new List<DatEntry>
                {
                    new DatEntry { GameName = "Some Game (USA)", Sha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }
                });

            var nesRemote = new RemoteGame
            {
                Series = nesPlatform,
                Release = new ReleaseInfo
                {
                    Title = "Super Mario Bros.nes",
                    Origin = "Super Mario Bros.nes",
                    ManifestSha1 = "cccccccccccccccccccccccccccccccccccccccc",
                    IsDatVerifiedHash = false
                }
            };

            var chdRemote = new RemoteGame
            {
                Series = _gbaPlatform,
                Release = new ReleaseInfo
                {
                    Title = "Some Disc.chd",
                    Origin = "Some Disc.chd",
                    ManifestSha1 = "dddddddddddddddddddddddddddddddddddddddd",
                    IsDatVerifiedHash = false
                }
            };

            Subject.IsSatisfiedBy(nesRemote, null).Accepted.Should().BeTrue();
            Subject.IsSatisfiedBy(chdRemote, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_raw_gba_when_dat_verified_or_matching_dat_entry()
        {
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("gba", _gbaPlatform.Title))
                .Returns(new List<DatEntry>
                {
                    new DatEntry { GameName = "Golden Sun (USA)", Sha1 = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee" }
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", null, "gba", _gbaPlatform.Title))
                .Returns(new DatEntry { GameName = "Golden Sun (USA)", Sha1 = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee" });

            var verifiedFlagRemote = new RemoteGame
            {
                Series = _gbaPlatform,
                Release = new ReleaseInfo
                {
                    Title = "Golden Sun.gba",
                    Origin = "Golden Sun.gba",
                    ManifestSha1 = "ffffffffffffffffffffffffffffffffffffffff",
                    IsDatVerifiedHash = true
                }
            };

            var datMatchedRemote = new RemoteGame
            {
                Series = _gbaPlatform,
                Release = new ReleaseInfo
                {
                    Title = "Golden Sun.gba",
                    Origin = "Golden Sun.gba",
                    ManifestSha1 = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee",
                    IsDatVerifiedHash = false
                }
            };

            Subject.IsSatisfiedBy(verifiedFlagRemote, null).Accepted.Should().BeTrue();
            Subject.IsSatisfiedBy(datMatchedRemote, null).Accepted.Should().BeTrue();
        }
    }
}
