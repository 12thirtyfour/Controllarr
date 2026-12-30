using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
{
    [TestFixture]
    public class ArchiveRepackServiceFixture : CoreTest<ArchiveRepackService>
    {
        private string _archivePath;

        [SetUp]
        public void Setup()
        {
            _archivePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".zip");
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_archivePath))
            {
                File.Delete(_archivePath);
            }
        }

        [Test]
        public void should_detect_and_strip_512_byte_smc_header()
        {
            // Given: a zip with an .smc file that has a 512-byte header + some fake data
            var fakeRomData = new byte[1024 + 512]; // Divisible by 1024, remainder 512

            using (var zip = ZipFile.Open(_archivePath, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("game.smc");
                using (var stream = entry.Open())
                {
                    stream.Write(fakeRomData, 0, fakeRomData.Length);
                }
            }

            // When
            Subject.RepackArchive(_archivePath);

            // Then: The archive should now contain a .sfc file of 1024 bytes
            using (var zip = ZipFile.OpenRead(_archivePath))
            {
                zip.Entries.Should().HaveCount(1);
                var newEntry = zip.Entries[0];
                newEntry.Name.Should().Be("game.sfc");
                newEntry.Length.Should().Be(1024);
            }
        }

        [Test]
        public void should_sync_single_rom_entry_name_to_match_renamed_archive()
        {
            var renamedArchivePath = Path.Combine(Path.GetTempPath(), "Super Mario Land.zip");
            if (File.Exists(renamedArchivePath))
            {
                File.Delete(renamedArchivePath);
            }

            try
            {
                using (var zip = ZipFile.Open(renamedArchivePath, ZipArchiveMode.Create))
                {
                    var entry = zip.CreateEntry("Super Mario Land (USA).gb");
                    using var stream = entry.Open();
                    stream.Write(new byte[] { 1, 2, 3, 4 }, 0, 4);
                }

                Subject.SyncSingleRomEntryName(renamedArchivePath);

                using (var zip = ZipFile.OpenRead(renamedArchivePath))
                {
                    zip.Entries.Should().HaveCount(1);
                    zip.Entries[0].FullName.Should().Be("Super Mario Land.gb");
                }
            }
            finally
            {
                if (File.Exists(renamedArchivePath))
                {
                    File.Delete(renamedArchivePath);
                }
            }
        }

        [Test]
        public void should_unwrap_nested_archive_and_strip_junk_files_to_single_rom_entry()
        {
            var outerArchivePath = Path.Combine(Path.GetTempPath(), "Chrono Trigger (USA).zip");
            var innerZipPath = Path.Combine(Path.GetTempPath(), "nested_" + Guid.NewGuid().ToString("N") + ".zip");

            try
            {
                using (var inner = ZipFile.Open(innerZipPath, ZipArchiveMode.Create))
                {
                    var romEntry = inner.CreateEntry("subfolder/Chrono Trigger.sfc");
                    using (var s = romEntry.Open())
                    {
                        s.Write(new byte[] { 10, 20, 30, 40 }, 0, 4);
                    }

                    var innerJunk = inner.CreateEntry("readme.txt");
                    using (var s = innerJunk.Open())
                    {
                        s.Write(new byte[] { 1, 2 }, 0, 2);
                    }
                }

                using (var outer = ZipFile.Open(outerArchivePath, ZipArchiveMode.Create))
                {
                    outer.CreateEntryFromFile(innerZipPath, "Chrono Trigger.zip");

                    var outerJunk = outer.CreateEntry("site_info.nfo");
                    using (var s = outerJunk.Open())
                    {
                        s.Write(new byte[] { 3, 4 }, 0, 2);
                    }

                    var macJunk = outer.CreateEntry("__MACOSX/._Chrono Trigger.zip");
                    using (var s = macJunk.Open())
                    {
                        s.Write(new byte[] { 5, 6 }, 0, 2);
                    }
                }

                Subject.SyncSingleRomEntryName(outerArchivePath);

                using (var zip = ZipFile.OpenRead(outerArchivePath))
                {
                    zip.Entries.Should().HaveCount(1);
                    zip.Entries[0].FullName.Should().Be("Chrono Trigger (USA).sfc");
                }
            }
            finally
            {
                if (File.Exists(outerArchivePath))
                {
                    File.Delete(outerArchivePath);
                }

                if (File.Exists(innerZipPath))
                {
                    File.Delete(innerZipPath);
                }
            }
        }

        [Test]
        public void should_strip_junk_files_when_zip_contains_one_rom_and_extra_files()
        {
            var archivePath = Path.Combine(Path.GetTempPath(), "Metroid (USA).zip");

            try
            {
                using (var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create))
                {
                    var romEntry = zip.CreateEntry("roms/Metroid.nes");
                    using (var s = romEntry.Open())
                    {
                        s.Write(new byte[] { 7, 8, 9 }, 0, 3);
                    }

                    var txtEntry = zip.CreateEntry("readme.txt");
                    using (var s = txtEntry.Open())
                    {
                        s.Write(new byte[] { 1, 2 }, 0, 2);
                    }

                    var thumbsEntry = zip.CreateEntry("Thumbs.db");
                    using (var s = thumbsEntry.Open())
                    {
                        s.Write(new byte[] { 1, 2 }, 0, 2);
                    }
                }

                Subject.SyncSingleRomEntryName(archivePath);

                using (var zip = ZipFile.OpenRead(archivePath))
                {
                    zip.Entries.Should().HaveCount(1);
                    zip.Entries[0].FullName.Should().Be("Metroid (USA).nes");
                }
            }
            finally
            {
                if (File.Exists(archivePath))
                {
                    File.Delete(archivePath);
                }
            }
        }

        [Test]
        public void should_unwrap_3do_multi_track_cue_bin_zip_and_ignore_ia_junk()
        {
            var workDir = Path.Combine(Path.GetTempPath(), "ars_3do_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);
            var zipPath = Path.Combine(workDir, "Crash 'n Burn (USA).zip");
            var extractDir = Path.Combine(workDir, "extracted");

            try
            {
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    using (var s = zip.CreateEntry("Crash 'n Burn (USA)/Crash 'n Burn (USA).cue").Open())
                    {
                        s.Write(Encoding.UTF8.GetBytes("FILE \"Crash 'n Burn (USA) (Track 1).bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\nFILE \"Crash 'n Burn (USA) (Track 2).bin\" BINARY\r\n  TRACK 02 AUDIO\r\n"));
                    }

                    using (var s = zip.CreateEntry("Crash 'n Burn (USA)/Crash 'n Burn (USA) (Track 1).bin").Open())
                    {
                        s.Write(new byte[] { 1, 2, 3, 4 });
                    }

                    using (var s = zip.CreateEntry("Crash 'n Burn (USA)/Crash 'n Burn (USA) (Track 2).bin").Open())
                    {
                        s.Write(new byte[] { 5, 6, 7, 8 });
                    }

                    using (var s = zip.CreateEntry("crash_meta.xml").Open())
                    {
                        s.Write(Encoding.UTF8.GetBytes("<metadata/>"));
                    }

                    using (var s = zip.CreateEntry("crash_files.xml").Open())
                    {
                        s.Write(Encoding.UTF8.GetBytes("<files/>"));
                    }

                    using (var s = zip.CreateEntry("readme.txt").Open())
                    {
                        s.Write(Encoding.UTF8.GetBytes("info"));
                    }

                    using (var s = zip.CreateEntry("cover.jpg").Open())
                    {
                        s.Write(new byte[] { 0xFF, 0xD8 });
                    }
                }

                var result = ArchiveRepackService.TryUnwrapGameFromArchive(zipPath, extractDir, out var primaryRomPath, out var companionTracks);

                result.Should().BeTrue();
                Path.GetFileName(primaryRomPath).Should().Be("Crash 'n Burn (USA).cue");
                companionTracks.Should().HaveCount(2);
                companionTracks.Select(Path.GetFileName).Should().BeEquivalentTo(new[]
                {
                    "Crash 'n Burn (USA) (Track 1).bin",
                    "Crash 'n Burn (USA) (Track 2).bin"
                });

                Directory.GetFiles(extractDir, "*", SearchOption.AllDirectories)
                    .Should().NotContain(f => f.EndsWith(".xml") || f.EndsWith(".txt") || f.EndsWith(".jpg"));
            }
            finally
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, true);
                }
            }
        }

        [Test]
        public void should_detect_whether_archive_has_valid_rom_entries()
        {
            var workDir = Path.Combine(Path.GetTempPath(), "ars_valid_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);
            var validZip = Path.Combine(workDir, "valid.zip");
            var junkZip = Path.Combine(workDir, "junk.zip");

            try
            {
                using (var zip = ZipFile.Open(validZip, ZipArchiveMode.Create))
                {
                    using (var s = zip.CreateEntry("readme.txt").Open())
                    {
                        s.Write(new byte[] { 1, 2 });
                    }

                    using (var s = zip.CreateEntry("Game (USA).cue").Open())
                    {
                        s.Write(new byte[] { 3, 4 });
                    }
                }

                using (var zip = ZipFile.Open(junkZip, ZipArchiveMode.Create))
                {
                    using (var s = zip.CreateEntry("item_meta.xml").Open())
                    {
                        s.Write(new byte[] { 1, 2 });
                    }

                    using (var s = zip.CreateEntry("readme.txt").Open())
                    {
                        s.Write(new byte[] { 3, 4 });
                    }
                }

                ArchiveRepackService.HasValidRomEntries(validZip).Should().BeTrue();
                ArchiveRepackService.HasValidRomEntries(junkZip).Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, true);
                }
            }
        }

        [Test]
        public void should_ignore_ia_junk_archives_and_inspect_nested_zips()
        {
            var workDir = Path.Combine(Path.GetTempPath(), "ars_nested_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);

            try
            {
                var jp2Zip = Path.Combine(workDir, "manual_jp2.zip");
                using (var zip = ZipFile.Open(jp2Zip, ZipArchiveMode.Create))
                {
                    using var s = zip.CreateEntry("manual_jp2/0001.jp2").Open();
                    s.Write(new byte[] { 1, 2, 3, 4 });
                }

                var innerGameZip = Path.Combine(workDir, "TheApprentice.zip");
                using (var zip = ZipFile.Open(innerGameZip, ZipArchiveMode.Create))
                {
                    using var s = zip.CreateEntry("TheApprentice.cue").Open();
                    s.Write(Encoding.UTF8.GetBytes("FILE \"TheApprentice.bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n"));
                }

                var junkContainerZip = Path.Combine(workDir, "only_ia_junk.zip");
                using (var zip = ZipFile.Open(junkContainerZip, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(jp2Zip, "manual_jp2.zip");
                    using var s = zip.CreateEntry("manual_chocr.html.gz").Open();
                    s.Write(new byte[] { 0x1F, 0x8B, 8, 0 });
                }

                var validNestedZip = Path.Combine(workDir, "theapprenticephilipscdi.zip");
                using (var zip = ZipFile.Open(validNestedZip, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(jp2Zip, "manual_jp2.zip");
                    zip.CreateEntryFromFile(innerGameZip, "TheApprentice.zip");
                }

                ArchiveRepackService.IsNonRomArchiveJunkFile(jp2Zip).Should().BeTrue();
                ArchiveRepackService.IsNonRomArchiveJunkFile("manual_hocr_searchtext.txt.gz").Should().BeTrue();
                ArchiveRepackService.IsNonRomArchiveJunkFile(innerGameZip).Should().BeFalse();

                ArchiveRepackService.HasValidRomEntries(junkContainerZip).Should().BeFalse();
                ArchiveRepackService.HasValidRomEntries(validNestedZip).Should().BeTrue();
                ArchiveRepackService.HasNestedArchiveEntries(junkContainerZip).Should().BeFalse();
                ArchiveRepackService.HasNestedArchiveEntries(validNestedZip).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, true);
                }
            }
        }

        [Test]
        public void should_unwrap_multi_level_nested_zip_and_7z_archives()
        {
            const string tiny7zBase64 = "N3q8ryccAAMNfPnNEQAAAAAAAAB8AAAAAAAAAEtTMMAAJxFGq5zdckZaF5///c8gAAEEBgABCREABwsBAAEjAwEBBV0AAIAADAcACAoBVT5cEwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgBuAGUAcwAAABQKAQAmAGLi6X7dARIKAQAmAGLi6X7dARMKAQBx6mLi6X7dARUGAQAggLaBAAA=";
            const string zipInside7zBase64 = "N3q8ryccAAMNsEr9WwAAAAAAAAB9AAAAAAAAAOCPeRUAKBK8YCiX1V06UEW0+OYC1yWvWPLyRREzfeYMUgGmbGRjSdAMCxi/KBBYRNWD/rgXmMmVgMi9VVg19GSxuw2QUnBpCUzbBjDxLf76cHt0rzFF5DNRvzn+AOkAAQQGAAEJWwAHCwEAASMDAQEFXQAAgAAMgI8ACAoBKGeMlwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgB6AGkAcAAAABQKAQBzTZX/H4DdARIKAQArkZP/H4DdARMKAQDZXpb/H4DdARUGAQAggLaBAAA=";

            var workDir = Path.Combine(Path.GetTempPath(), "ars_multi_nested_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);

            try
            {
                var inner7zPath = Path.Combine(workDir, "inner.7z");
                File.WriteAllBytes(inner7zPath, Convert.FromBase64String(tiny7zBase64));

                var zipContaining7zPath = Path.Combine(workDir, "zip_containing_7z.zip");
                using (var zip = ZipFile.Open(zipContaining7zPath, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(inner7zPath, "USA/inner.7z");
                }

                var zipInside7zPath = Path.Combine(workDir, "zip_inside_7z.7z");
                File.WriteAllBytes(zipInside7zPath, Convert.FromBase64String(zipInside7zBase64));

                var threeLevelZipPath = Path.Combine(workDir, "three_level.zip");
                using (var zip = ZipFile.Open(threeLevelZipPath, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(zipInside7zPath, "Nested/level2.7z");
                }

                ArchiveRepackService.HasNestedArchiveEntries(zipContaining7zPath).Should().BeTrue();
                ArchiveRepackService.HasValidRomEntries(zipContaining7zPath).Should().BeTrue();
                ArchiveRepackService.IsMultiGameArchive(zipContaining7zPath).Should().BeTrue();

                ArchiveRepackService.HasNestedArchiveEntries(zipInside7zPath).Should().BeTrue();
                ArchiveRepackService.HasValidRomEntries(zipInside7zPath).Should().BeTrue();
                ArchiveRepackService.IsMultiGameArchive(zipInside7zPath).Should().BeTrue();

                var extract1 = Path.Combine(workDir, "ex1");
                ArchiveRepackService.TryUnwrapGameFromArchive(zipContaining7zPath, extract1, out var primary1, out _).Should().BeTrue();
                Path.GetFileName(primary1).Should().Be("TestGame (USA).nes");
                File.ReadAllText(primary1).Should().Be("NESDATA");

                var extract2 = Path.Combine(workDir, "ex2");
                ArchiveRepackService.TryUnwrapGameFromArchive(zipInside7zPath, extract2, out var primary2, out _).Should().BeTrue();
                Path.GetFileName(primary2).Should().Be("TestGame (USA).nes");
                File.ReadAllText(primary2).Should().Be("NESDATA");

                var extract3 = Path.Combine(workDir, "ex3");
                ArchiveRepackService.TryUnwrapGameFromArchive(threeLevelZipPath, extract3, out var primary3, out _).Should().BeTrue();
                Path.GetFileName(primary3).Should().Be("TestGame (USA).nes");
                File.ReadAllText(primary3).Should().Be("NESDATA");
            }
            finally
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, true);
                }
            }
        }

        [Test]
        public void should_normalize_archive_entry_paths_and_reject_traversal()
        {
            var root = Path.Combine(Path.GetTempPath(), "ars_paths_" + Guid.NewGuid().ToString("N"));
            var expected = Path.GetFullPath(Path.Combine(root, "USA", "Game.nes"));

            ArchiveRepackService.ToSafeExtractPath(root, @"\USA\Game.nes", preserveRelativePaths: true).Should().Be(expected);
            ArchiveRepackService.ToSafeExtractPath(root, "/USA/Game.nes", preserveRelativePaths: true).Should().Be(expected);
            ArchiveRepackService.ToSafeExtractPath(root, "../../evil.nes", preserveRelativePaths: true).Should().BeNull();
        }

        [Test]
        public void should_iterate_non_solid_sharpcompress_archive_without_extract_all_entries_error()
        {
            var workDir = Path.Combine(Path.GetTempPath(), "ars_nonsolid_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);

            try
            {
                var tarPath = Path.Combine(workDir, "pack.tar");
                using (var stream = File.Create(tarPath))
                using (var writer = SharpCompress.Writers.WriterFactory.OpenWriter(stream, SharpCompress.Common.ArchiveType.Tar, new SharpCompress.Writers.WriterOptions(SharpCompress.Common.CompressionType.None)))
                {
                    using var data1 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("ROM1"));
                    writer.Write("Game One (USA).nes", data1, null);
                    using var data2 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("ROM2"));
                    writer.Write("Sub/Game Two (USA).nes", data2, null);
                }

                var extracted = new Dictionary<string, string>();
                ArchiveRepackService.ForEachArchiveEntry(tarPath, (key, openStream) =>
                {
                    using var s = openStream();
                    using var reader = new StreamReader(s);
                    extracted[key] = reader.ReadToEnd();
                });

                extracted.Should().HaveCount(2);
                extracted["Game One (USA).nes"].Should().Be("ROM1");
                extracted["Sub/Game Two (USA).nes"].Should().Be("ROM2");
            }
            finally
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, true);
                }
            }
        }

        [TestCase("raw scans/manual.7z", true)]
        [TestCase("sonic adventure 2 instruction manual.zip", true)]
        [TestCase("DLC.rar", true)]
        [TestCase("SA2_Menu_Themes.zip", true)]
        [TestCase("[LOGS] Klax (USA) (Unl).zip", true)]
        [TestCase("[RLOGS] Klax (USA) (Unl).zip", true)]
        [TestCase("Sonic Adventure 2 (USA).zip", false)]
        [TestCase("MegaRace (USA).cue", false)]
        public void should_detect_non_rom_bonus_archives(string pathOrName, bool expectedJunk)
        {
            ArchiveRepackService.IsNonRomArchiveJunkFile(pathOrName).Should().Be(expectedJunk);
        }

        [Test]
        public void should_recognize_neo_geo_split_chip_zip_as_valid_rom_and_non_extractable()
        {
            var workDir = Path.Combine(Path.GetTempPath(), "ars_neogeo_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);
            var zipPath = Path.Combine(workDir, "breakers.zip");

            try
            {
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    foreach (var chipName in new[] { "230-p1.p1", "230-m1.m1", "230-v1.v1", "230-c1.c1" })
                    {
                        var entry = zip.CreateEntry(chipName);
                        using var s = entry.Open();
                        s.Write(new byte[] { 1, 2, 3, 4 });
                    }
                }

                ArchiveRepackService.HasValidRomEntries(zipPath).Should().BeTrue();
                ArchiveRepackService.IsSplitChipRomZip(zipPath).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, true);
                }
            }
        }

        [Test]
        public void should_not_rewrite_archive_when_no_headered_smc_entry_exists()
        {
            using (var zip = ZipFile.Open(_archivePath, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("Super Mario Bros. (USA).nes");
                using var stream = entry.Open();
                stream.Write(new byte[] { 1, 2, 3, 4 }, 0, 4);
            }

            var originalWriteTime = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(_archivePath, originalWriteTime);

            Subject.RepackArchive(_archivePath);

            File.GetLastWriteTimeUtc(_archivePath).Should().Be(originalWriteTime);
        }

        [Test]
        public void should_detect_split_chip_rom_zip_with_bin_chip_naming_and_platform_slug()
        {
            var workDir = Path.Combine(Path.GetTempPath(), "ars_neogeo_chips_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);
            var chipNamedBinZip = Path.Combine(workDir, "Andro Dunos.zip");
            var genericBinZip = Path.Combine(workDir, "Andro Dunos Generic.zip");
            var collectionPackZip = Path.Combine(workDir, "Neo Geo Collection.zip");

            try
            {
                using (var zip = ZipFile.Open(chipNamedBinZip, ZipArchiveMode.Create))
                {
                    foreach (var chipName in new[] { "049-p1.bin", "049-c1.bin", "049-s1.bin", "049-m1.bin", "049-v1.bin" })
                    {
                        using var s = zip.CreateEntry(chipName).Open();
                        s.Write(new byte[] { 1, 2, 3, 4 });
                    }
                }

                using (var zip = ZipFile.Open(genericBinZip, ZipArchiveMode.Create))
                {
                    foreach (var chipName in new[] { "prog.bin", "gfx1.bin", "snd.bin" })
                    {
                        using var s = zip.CreateEntry(chipName).Open();
                        s.Write(new byte[] { 1, 2, 3, 4 });
                    }
                }

                using (var zip = ZipFile.Open(collectionPackZip, ZipArchiveMode.Create))
                {
                    foreach (var gameZip in new[] { "androdun.zip", "mslug.zip" })
                    {
                        using var s = zip.CreateEntry(gameZip).Open();
                        s.Write(new byte[] { 1, 2, 3, 4 });
                    }
                }

                ArchiveRepackService.IsSplitChipRomZip(chipNamedBinZip).Should().BeTrue();
                ArchiveRepackService.IsSplitChipRomZip(genericBinZip).Should().BeFalse();
                ArchiveRepackService.IsSplitChipRomZip(genericBinZip, "neogeo").Should().BeTrue();
                ArchiveRepackService.IsSplitChipRomZip(collectionPackZip, "neogeo").Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, true);
                }
            }
        }
    }
}
