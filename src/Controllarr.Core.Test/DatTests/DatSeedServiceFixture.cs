using System;
using System.Collections.Generic;
using System.IO;
using Controllarr.Core.Dat;
using Controllarr.Core.Dat.Commands;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DatTests
{
    [TestFixture]
    public class DatSeedServiceFixture : CoreTest<DatSeedService>
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "dat_seed_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        [Test]
        public void should_export_and_reimport_compact_seed_bundle()
        {
            var seedPath = Path.Combine(_tempDir, "dat-seed.json.gz");

            Mocker.GetMock<IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<DatFile>
                {
                    new DatFile { Id = 1, Name = "Nintendo 64DD (No-Intro)", Description = "64dd", Category = "No-Intro", ContentHash = "abc" }
                });

            Mocker.GetMock<IDatCacheService>()
                .Setup(s => s.GetEntriesForDatFile(1))
                .Returns(new List<DatEntry>
                {
                    new DatEntry { Id = 10, DatFileId = 1, GameName = "F-Zero X - Expansion Kit", RomName = "F-Zero X - Expansion Kit (Japan).ndd", Crc32 = "12345678", Sha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }
                });

            var exported = Subject.ExportSeedBundle(seedPath);
            exported.Should().Be(1);
            File.Exists(seedPath).Should().BeTrue();

            IReadOnlyList<(DatFile DatFile, List<DatEntry> Entries)> capturedBatch = null;
            Mocker.GetMock<IDatCacheService>()
                .Setup(s => s.InsertBatch(It.IsAny<IReadOnlyList<(DatFile DatFile, List<DatEntry> Entries)>>()))
                .Callback<IReadOnlyList<(DatFile DatFile, List<DatEntry> Entries)>>(b => capturedBatch = b)
                .Returns(new List<DatFile> { new DatFile { Id = 1 } });

            var imported = Subject.ImportSeedBundleIfPresent(seedPath);
            imported.Should().Be(1);
            capturedBatch.Should().NotBeNull();
            capturedBatch.Should().ContainSingle();
            capturedBatch[0].DatFile.Description.Should().Be("64dd");
            capturedBatch[0].Entries.Should().ContainSingle(e => e.Crc32 == "12345678");
        }

        [Test]
        public void should_queue_full_platform_dat_sync_on_first_run_when_cache_empty()
        {
            Mocker.GetMock<IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<DatFile>());

            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IManageCommandQueue>().Verify(
                q => q.Push(
                    It.Is<UpdateDatCatalogsCommand>(c => c.AllPlatforms),
                    It.IsAny<CommandPriority>(),
                    It.IsAny<CommandTrigger>()),
                Times.Once);
        }

        [Test]
        public void should_skip_first_run_seed_when_dat_cache_already_populated()
        {
            Mocker.GetMock<IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<DatFile> { new DatFile { Id = 1, Name = "Existing" } });

            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IManageCommandQueue>().Verify(
                q => q.Push(
                    It.IsAny<UpdateDatCatalogsCommand>(),
                    It.IsAny<CommandPriority>(),
                    It.IsAny<CommandTrigger>()),
                Times.Never);
        }
    }
}
