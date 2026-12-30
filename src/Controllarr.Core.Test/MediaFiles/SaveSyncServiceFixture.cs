using System;
using System.IO;
using Controllarr.Core.MediaFiles.Saves;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
{
    [TestFixture]
    public class SaveSyncServiceFixture : CoreTest<SaveSyncService>
    {
        private string _tempDir;
        private string _deviceRoot;
        private string _backupRoot;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "Controllarr_SaveSyncTests_" + Guid.NewGuid().ToString("N"));
            _deviceRoot = Path.Combine(_tempDir, "device");
            _backupRoot = Path.Combine(_tempDir, "backup");
            Directory.CreateDirectory(_deviceRoot);
            Directory.CreateDirectory(_backupRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void should_scan_and_backup_saves_preserving_bak_copies()
        {
            var savesDir = Path.Combine(_deviceRoot, "saves", "SNES");
            Directory.CreateDirectory(savesDir);
            var srcSave = Path.Combine(savesDir, "Chrono Trigger.srm");
            File.WriteAllText(srcSave, "NEW_SAVE_DATA");
            File.SetLastWriteTimeUtc(srcSave, DateTime.UtcNow);

            var bakDir = Path.Combine(_backupRoot, "SNES");
            Directory.CreateDirectory(bakDir);
            var existingBak = Path.Combine(bakDir, "Chrono Trigger.srm");
            File.WriteAllText(existingBak, "OLD_SAVE_DATA");
            File.SetLastWriteTimeUtc(existingBak, DateTime.UtcNow.AddHours(-2));

            var scan = Subject.ScanSaves(_deviceRoot, _backupRoot, "mister");
            scan.TotalCount.Should().Be(1);
            scan.UpdatedCount.Should().Be(1);
            scan.Items[0].Status.Should().Be("NewerInSource");

            var syncResult = Subject.SyncSaves(new SaveSyncRequest
            {
                SourceMountPath = _deviceRoot,
                BackupPath = _backupRoot,
                Preset = "mister",
                Direction = SaveSyncDirection.Backup,
                KeepPreviousBackup = true
            });

            syncResult.CopiedToBackupCount.Should().Be(1);
            syncResult.BackedUpPreviousCount.Should().Be(1);
            File.ReadAllText(existingBak).Should().Be("NEW_SAVE_DATA");
            Directory.GetFiles(bakDir, "Chrono Trigger.srm.*.bak").Should().HaveCount(1);
        }

        [Test]
        public void should_perform_bidirectional_newest_wins_sync()
        {
            var srcSave = Path.Combine(_deviceRoot, "Pokemon.sav");
            var bakSave = Path.Combine(_backupRoot, "Zelda.srm");
            File.WriteAllText(srcSave, "DEVICE_SAVE");
            File.WriteAllText(bakSave, "BACKUP_SAVE");

            var syncResult = Subject.SyncSaves(new SaveSyncRequest
            {
                SourceMountPath = _deviceRoot,
                BackupPath = _backupRoot,
                Preset = "generic",
                Direction = SaveSyncDirection.Bidirectional,
                KeepPreviousBackup = false
            });

            syncResult.CopiedToBackupCount.Should().Be(1);
            syncResult.RestoredToDeviceCount.Should().Be(1);
            File.ReadAllText(Path.Combine(_backupRoot, "Pokemon.sav")).Should().Be("DEVICE_SAVE");
            File.ReadAllText(Path.Combine(_deviceRoot, "Zelda.srm")).Should().Be("BACKUP_SAVE");
        }
    }
}
