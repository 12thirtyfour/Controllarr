using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.LibraryImportTests
{
    [TestFixture]
    public class UnmanagedDiskScannerFixture : CoreTest<UnmanagedDiskScanner>
    {
        private Mock<IPlatformService> _seriesService;
        private Mock<IGameService> _episodeService;
        private string _tempPath;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IPlatformCatalogService>().Setup(c => c.GetAll()).Returns(new List<PlatformDefinition>
            {
                new PlatformDefinition { RomFileExtensions = new List<string> { ".smc", ".sfc", ".nes" } }
            });
            _seriesService = Mocker.GetMock<IPlatformService>();
            _episodeService = Mocker.GetMock<IGameService>();

            var datCache = Mocker.GetMock<IDatCacheService>();
            datCache.Setup(c => c.FindByCrc32(It.IsAny<string>())).Returns(new DatEntry());
            datCache.Setup(c => c.FindByMd5(It.IsAny<string>())).Returns(new DatEntry());
            datCache.Setup(c => c.FindBySha1(It.IsAny<string>())).Returns(new DatEntry());
            datCache.Setup(c => c.FindBySha256(It.IsAny<string>())).Returns(new DatEntry());

            _tempPath = Path.Combine(Path.GetTempPath(), "UnmanagedDiskScannerTests");
            if (Directory.Exists(_tempPath))
            {
                Directory.Delete(_tempPath, true);
            }

            Directory.CreateDirectory(_tempPath);
        }

        [TearDown]
        public void Teardown()
        {
            if (Directory.Exists(_tempPath))
            {
                Directory.Delete(_tempPath, true);
            }
        }

        [Test]
        public void Scan_FlatDirectory_ShouldReturnItems()
        {
            // Arrange
            var romPath = Path.Combine(_tempPath, "Super Mario World (USA).sfc");
            File.WriteAllBytes(romPath, new byte[] { 1, 2, 3 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(c => c.FindBySha256(It.IsAny<string>()))
                .Returns(new DatEntry
                {
                    GameName = "Super Mario World (USA)",
                    RomName = "Super Mario World (USA).sfc"
                });

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 1, Title = "SNES" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Game>
            {
                new Game { Id = 1, Title = "Super Mario World", PlatformId = 1 }
            });

            // Act
            var results = Subject.Scan(_tempPath);

            // Assert
            results.Should().HaveCount(1);
            results.First().Episodes.First().Title.Should().Be("Super Mario World");
            results.First().Series.Title.Should().Be("SNES");
            results.First().IsHighConfidenceMatch.Should().BeTrue();
            results.First().Hashes.Should().ContainKey("SHA-256");
            results.First().Hashes.Should().ContainKey("SHA-1");
            results.First().Hashes.Should().ContainKey("MD5");
            results.First().Hashes.Should().ContainKey("CRC32");
        }

        [Test]
        public void Scan_BucketedDirectory_ShouldReturnItems()
        {
            // Arrange
            var bucketDir = Path.Combine(_tempPath, "A-F");
            Directory.CreateDirectory(bucketDir);
            var romPath = Path.Combine(bucketDir, "Chrono Trigger (USA).sfc");
            File.WriteAllBytes(romPath, new byte[] { 1, 2, 3 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(c => c.FindBySha256(It.IsAny<string>()))
                .Returns(new DatEntry
                {
                    GameName = "Chrono Trigger (USA)",
                    RomName = "Chrono Trigger (USA).sfc"
                });

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 1, Title = "SNES" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Game>
            {
                new Game { Id = 2, Title = "Chrono Trigger", PlatformId = 1 }
            });

            // Act
            var results = Subject.Scan(_tempPath);

            // Assert
            results.Should().HaveCount(1);
            results.First().Episodes.First().Title.Should().Be("Chrono Trigger");
        }

        [Test]
        public void Inspect_ZipHashes_WithoutExtraction()
        {
            // Arrange
            var zipPath = Path.Combine(_tempPath, "Game.zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("Game.nes");
                using (var stream = entry.Open())
                {
                    stream.Write(new byte[] { 1, 2, 3, 4 }, 0, 4);
                }
            }

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 2, Title = "NES" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(2)).Returns(new List<Game>
            {
                new Game { Id = 3, Title = "Game", PlatformId = 2 }
            });

            // Act
            var results = Subject.Scan(_tempPath);

            // Assert
            results.Should().HaveCount(1);
            results.First().Hashes.Should().ContainKey("CRC32");
            results.First().Hashes.Should().ContainKey("SHA-1");
            results.First().Hashes.Should().ContainKey("SHA-256");
        }

        [Test]
        public void Scan_ShouldResolveGameFromUnifiedDatHashWhenFilenameIsObscured()
        {
            var romPath = Path.Combine(_tempPath, "unlabeled_dump_01.sfc");
            File.WriteAllBytes(romPath, new byte[] { 9, 8, 7 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(c => c.FindBySha256(It.IsAny<string>()))
                .Returns(new DatEntry
                {
                    GameName = "EarthBound (USA)",
                    RomName = "EarthBound (USA).sfc"
                });

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 1, Title = "Super Nintendo Entertainment System" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Game>
            {
                new Game { Id = 42, Title = "EarthBound", PlatformId = 1, RegionNumber = 1 }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().HaveCount(1);
            results.First().Series.Title.Should().Be("Super Nintendo Entertainment System");
            results.First().Episodes.First().Title.Should().Be("EarthBound");
            results.First().SeasonNumber.Should().Be(1);
            results.First().IsHighConfidenceMatch.Should().BeTrue();
        }

        [Test]
        public void Scan_MultiRomCollectionArchive_ShouldReturnIndividualItemsForEachRom()
        {
            var zipPath = Path.Combine(_tempPath, "@NES2.0 2023-12-16.zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry1 = archive.CreateEntry("Super Mario Bros (USA).nes");
                using (var s1 = entry1.Open())
                {
                    s1.Write(new byte[] { 10, 20, 30 }, 0, 3);
                }

                var entry2 = archive.CreateEntry("The Legend of Zelda (USA).nes");
                using (var s2 = entry2.Open())
                {
                    s2.Write(new byte[] { 40, 50, 60 }, 0, 3);
                }

                var entryJunk = archive.CreateEntry("readme.txt");
                using (var sJunk = entryJunk.Open())
                {
                    sJunk.Write(new byte[] { 1, 1, 1 }, 0, 3);
                }
            }

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 10, Title = "Nintendo Entertainment System", CleanTitle = "nes" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(10)).Returns(new List<Game>
            {
                new Game { Id = 101, Title = "Super Mario Bros", PlatformId = 10 },
                new Game { Id = 102, Title = "The Legend of Zelda", PlatformId = 10 }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().HaveCount(2);
            results.Should().Contain(i => i.Name == "Super Mario Bros (USA)" && i.Path.Contains(".zip#Super Mario Bros (USA).nes"));
            results.Should().Contain(i => i.Name == "The Legend of Zelda (USA)" && i.Path.Contains(".zip#The Legend of Zelda (USA).nes"));
            results.All(i => i.Series != null && i.Series.Title == "Nintendo Entertainment System").Should().BeTrue();
            results.All(i => i.Hashes.ContainsKey("CRC32")).Should().BeTrue();
        }

        [Test]
        public void Scan_ShouldIgnoreNonGameFilesAndJunkInsideDirectories()
        {
            var romPath = Path.Combine(_tempPath, "Mega Man 2 (USA).nes");
            File.WriteAllBytes(romPath, new byte[] { 1, 2, 3 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(c => c.FindBySha256(It.IsAny<string>()))
                .Returns(new DatEntry
                {
                    GameName = "Mega Man 2 (USA)",
                    RomName = "Mega Man 2 (USA).nes"
                });

            var junkVideo = Path.Combine(_tempPath, "trailer.mp4");
            File.WriteAllBytes(junkVideo, new byte[] { 4, 5, 6 });

            var junkText = Path.Combine(_tempPath, "info.nfo");
            File.WriteAllBytes(junkText, new byte[] { 7, 8, 9 });

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 10, Title = "Nintendo Entertainment System", CleanTitle = "nes" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(10)).Returns(new List<Game>
            {
                new Game { Id = 103, Title = "Mega Man 2", PlatformId = 10 }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().HaveCount(1);
            results.First().Name.Should().Be("Mega Man 2");
            results.First().Path.Should().EndWith("Mega Man 2 (USA).nes");
        }

        [Test]
        public void Scan_RegionSubfolders_ShouldAutodetectPlatformFromExclusiveExtension()
        {
            var usaDir = Path.Combine(_tempPath, "USA");
            Directory.CreateDirectory(usaDir);
            var romPath = Path.Combine(usaDir, "Castlevania (USA).nes");
            File.WriteAllBytes(romPath, new byte[] { 1, 2, 3 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(c => c.FindBySha256(It.IsAny<string>()))
                .Returns(new DatEntry
                {
                    GameName = "Castlevania (USA)",
                    RomName = "Castlevania (USA).nes"
                });

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 10, Title = "Nintendo Entertainment System", CleanTitle = "nes" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(10)).Returns(new List<Game>
            {
                new Game { Id = 104, Title = "Castlevania", PlatformId = 10 }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().HaveCount(1);
            results.First().Series.Should().NotBeNull();
            results.First().Series.Title.Should().Be("Nintendo Entertainment System");
            results.First().Episodes.First().Title.Should().Be("Castlevania");
        }

        [Test]
        public void Scan_NestedZipCollectionArchive_ShouldExtractInnerRomDetailsAndIdentifyPlatform()
        {
            var innerZipMemory = new MemoryStream();
            using (var innerArchive = new ZipArchive(innerZipMemory, ZipArchiveMode.Create, true))
            {
                var romEntry = innerArchive.CreateEntry("Metroid (USA).nes");
                using (var romStream = romEntry.Open())
                {
                    romStream.Write(new byte[] { 11, 22, 33, 44 }, 0, 4);
                }
            }

            innerZipMemory.Position = 0;
            var collectionZipPath = Path.Combine(_tempPath, "NES 1G1R Collection.zip");
            using (var outerArchive = ZipFile.Open(collectionZipPath, ZipArchiveMode.Create))
            {
                var nestedZipEntry = outerArchive.CreateEntry("Metroid (USA).zip");
                using (var outerStream = nestedZipEntry.Open())
                {
                    innerZipMemory.CopyTo(outerStream);
                }
            }

            Mocker.GetMock<IDatCacheService>()
                .Setup(c => c.FindByCrc32(It.IsAny<string>()))
                .Returns(new DatEntry
                {
                    GameName = "Metroid (USA)",
                    RomName = "Metroid (USA).nes"
                });

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 10, Title = "Nintendo Entertainment System", CleanTitle = "nes" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(10)).Returns(new List<Game>
            {
                new Game { Id = 105, Title = "Metroid", PlatformId = 10 }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().HaveCount(1);
            results.First().Name.Should().Be("Metroid");
            results.First().Series.Should().NotBeNull();
            results.First().Series.Title.Should().Be("Nintendo Entertainment System");
            results.First().Episodes.First().Title.Should().Be("Metroid");
            results.First().Hashes.Should().ContainKey("CRC32");
        }

        [Test]
        public void Scan_MultiDiscCollectionZip_ShouldImportEachGameDiscSeparately()
        {
            var collectionZipPath = Path.Combine(_tempPath, "Sega CD Collection.zip");
            using (var archive = ZipFile.Open(collectionZipPath, ZipArchiveMode.Create))
            {
                var entry1 = archive.CreateEntry("Sonic CD (USA)/Sonic CD (USA).cue");
                using (var s1 = entry1.Open())
                {
                    s1.Write(new byte[] { 1, 2, 3, 4 }, 0, 4);
                }

                var entry2 = archive.CreateEntry("Sonic CD (USA)/Sonic CD (USA) (Track 1).bin");
                using (var s2 = entry2.Open())
                {
                    s2.Write(new byte[] { 5, 6, 7, 8 }, 0, 4);
                }

                var entry3 = archive.CreateEntry("Lunar (USA)/Lunar (USA).cue");
                using (var s3 = entry3.Open())
                {
                    s3.Write(new byte[] { 9, 10, 11, 12 }, 0, 4);
                }

                var entry4 = archive.CreateEntry("Lunar (USA)/Lunar (USA) (Track 1).bin");
                using (var s4 = entry4.Open())
                {
                    s4.Write(new byte[] { 13, 14, 15, 16 }, 0, 4);
                }
            }

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 20, Title = "Sega CD", CleanTitle = "segacd", TitleSlug = "sega-cd" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(20)).Returns(new List<Game>
            {
                new Game { Id = 201, Title = "Sonic CD", PlatformId = 20 },
                new Game { Id = 202, Title = "Lunar", PlatformId = 20 }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().HaveCount(2);
            results.Should().Contain(r => r.Name == "Sonic CD (USA)");
            results.Should().Contain(r => r.Name == "Lunar (USA)");
        }

        [Test]
        public void Scan_HashMatchedFileWithCompletelyWrongFilename_ShouldUseDatAsAuthorityForTitleRegionAndVersion()
        {
            var romPath = Path.Combine(_tempPath, "totally_wrong_name (Japan) (Beta).nes");
            var payload = new byte[] { 10, 20, 30, 40 };
            File.WriteAllBytes(romPath, payload);

            string sha1Hex;
            using (var sha1 = System.Security.Cryptography.SHA1.Create())
            {
                sha1Hex = System.BitConverter.ToString(sha1.ComputeHash(payload)).Replace("-", string.Empty).ToLowerInvariant();
            }

            var datEntry = new DatEntry
            {
                GameName = "Super Mario Bros. (Europe) (Rev 1)",
                RomName = "Super Mario Bros. (Europe) (Rev 1).nes",
                Sha1 = sha1Hex
            };

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1Hex, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    DatEntry = datEntry,
                    PlatformSlug = "nes"
                });

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 10, Title = "Nintendo Entertainment System", CleanTitle = "nes" }
            });

            _episodeService.Setup(s => s.GetEpisodeBySeries(10)).Returns(new List<Game>
            {
                new Game { Id = 1001, Title = "Super Mario Bros.", PlatformId = 10, RegionNumber = 2, FinaleType = "Retail (v1.0)" },
                new Game { Id = 1002, Title = "Super Mario Bros.", PlatformId = 10, RegionNumber = 2, FinaleType = "Rev 1" },
                new Game { Id = 1003, Title = "Super Mario Bros.", PlatformId = 10, RegionNumber = 3, FinaleType = "Retail (v1.0)" }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().HaveCount(1);
            var item = results.First();
            item.IsHighConfidenceMatch.Should().BeTrue();
            item.Name.Should().Be("Super Mario Bros.");
            item.SeasonNumber.Should().Be(2);
            item.Episodes.Should().ContainSingle();
            item.Episodes[0].Id.Should().Be(1002);
            item.Episodes[0].FinaleType.Should().Be("Rev 1");
        }

        [Test]
        public void ComputeFileOrArchiveHashes_3doZipWithCueBinAndIaJunk_ShouldVerifyBinTrackAgainstDatWithoutExtracting()
        {
            var zipPath = Path.Combine(_tempPath, "Crash 'n Burn (USA).zip");
            var cueBytes = Encoding.UTF8.GetBytes("FILE \"Crash 'n Burn (USA).bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n");
            var binBytes = new byte[4096];
            new Random(42).NextBytes(binBytes);

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s = archive.CreateEntry("crash_n_burn_meta.xml").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("<metadata><title>Crash 'n Burn</title></metadata>"));
                }

                using (var s = archive.CreateEntry("Crash 'n Burn (USA).cue").Open())
                {
                    s.Write(cueBytes, 0, cueBytes.Length);
                }

                using (var s = archive.CreateEntry("Crash 'n Burn (USA).bin").Open())
                {
                    s.Write(binBytes, 0, binBytes.Length);
                }

                using (var s = archive.CreateEntry("crash_n_burn_files.xml").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("<files/>"));
                }

                using (var s = archive.CreateEntry("crash_n_burn_archive.torrent").Open())
                {
                    s.Write(new byte[] { 1, 2, 3 });
                }

                using (var s = archive.CreateEntry("cover.jpg").Open())
                {
                    s.Write(new byte[] { 0xFF, 0xD8, 0xFF });
                }

                using (var s = archive.CreateEntry("readme.txt").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("Uploaded to Internet Archive"));
                }
            }

            string binCrc;
            string binSha1;
            string binMd5;
            using (var reopened = ZipFile.OpenRead(zipPath))
            {
                binCrc = reopened.GetEntry("Crash 'n Burn (USA).bin").Crc32.ToString("x8").ToLowerInvariant();
            }

            using (var sha1 = System.Security.Cryptography.SHA1.Create())
            {
                binSha1 = BitConverter.ToString(sha1.ComputeHash(binBytes)).Replace("-", string.Empty).ToLowerInvariant();
            }

            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                binMd5 = BitConverter.ToString(md5.ComputeHash(binBytes)).Replace("-", string.Empty).ToLowerInvariant();
            }

            var datCache = Mocker.GetMock<IDatCacheService>();
            var datEntry = new DatEntry
            {
                GameName = "Crash 'n Burn (USA)",
                RomName = "Crash 'n Burn (USA).bin",
                Crc32 = binCrc,
                Sha1 = binSha1,
                Md5 = binMd5
            };
            datCache.Setup(d => d.FindByCrc32(binCrc)).Returns(datEntry);
            datCache.Setup(d => d.FindBestMatch(binCrc, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(datEntry);

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipPath, new[] { ".chd", ".iso", ".cue", ".bin" }, datCache.Object);

            hashes.Should().ContainKey("CRC32").WhoseValue.Should().Be(binCrc);
            hashes.Should().ContainKey("SHA-1").WhoseValue.Should().Be(binSha1);
            hashes.Should().ContainKey("MD5").WhoseValue.Should().Be(binMd5);
            hashes.Should().ContainKey("ROM_NAME").WhoseValue.Should().Be("Crash 'n Burn (USA).bin");
            Directory.GetFiles(_tempPath).Should().ContainSingle().Which.Should().Be(zipPath);
        }

        [Test]
        public void ComputeFileOrArchiveHashes_JunkOnlyZip_ShouldReturnEmptyHashes()
        {
            var zipPath = Path.Combine(_tempPath, "JunkOnly (USA).zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s = archive.CreateEntry("item_meta.xml").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("<metadata/>"));
                }

                using (var s = archive.CreateEntry("readme.txt").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("Just text"));
                }
            }

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipPath);
            hashes.Should().BeEmpty();
        }

        [Test]
        public void ComputeFileOrArchiveHashes_LooseCueWithUnmatchedCueHash_ShouldFallbackToReferencedBinTrack()
        {
            var cuePath = Path.Combine(_tempPath, "Road Rash (USA).cue");
            var binPath = Path.Combine(_tempPath, "Road Rash (USA).bin");
            var binPayload = new byte[2048];
            new Random(7).NextBytes(binPayload);

            File.WriteAllText(cuePath, "FILE \"Road Rash (USA).bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n");
            File.WriteAllBytes(binPath, binPayload);

            string binSha1;
            using (var sha1 = System.Security.Cryptography.SHA1.Create())
            {
                binSha1 = BitConverter.ToString(sha1.ComputeHash(binPayload)).Replace("-", string.Empty).ToLowerInvariant();
            }

            var datCache = Mocker.GetMock<IDatCacheService>();
            var datEntry = new DatEntry
            {
                GameName = "Road Rash (USA)",
                RomName = "Road Rash (USA).bin",
                Sha1 = binSha1
            };
            datCache.Setup(d => d.FindBySha1(binSha1)).Returns(datEntry);
            datCache.Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), binSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(datEntry);

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(cuePath, new[] { ".chd", ".iso", ".cue", ".bin" }, datCache.Object);

            hashes.Should().ContainKey("SHA-1").WhoseValue.Should().Be(binSha1);
            hashes.Should().ContainKey("ROM_NAME").WhoseValue.Should().Be("Road Rash (USA).cue");
        }

        [Test]
        public void ComputeFileOrArchiveHashes_CorruptRomWithMatchingSfv_ShouldComputeActualFileHash()
        {
            var romPath = Path.Combine(_tempPath, "Super Mario World (USA).sfc");
            var sfvPath = Path.Combine(_tempPath, "release.sfv");

            var actualBytes = Encoding.ASCII.GetBytes("CORRUPTED_ROM_PAYLOAD");
            File.WriteAllBytes(romPath, actualBytes);

            var fakeSfvCrc = "b19ed489";
            File.WriteAllText(sfvPath, $"Super Mario World (USA).sfc {fakeSfvCrc}\r\n");

            var datCache = Mocker.GetMock<IDatCacheService>();
            var datEntry = new DatEntry
            {
                GameName = "Super Mario World (USA)",
                RomName = "Super Mario World (USA).sfc",
                Crc32 = fakeSfvCrc,
                Sha1 = "da39a3ee5e6b4b0d3255bfef95601890afd80709"
            };
            datCache.Setup(d => d.FindByCrc32(fakeSfvCrc)).Returns(datEntry);
            datCache.Setup(d => d.FindBestMatch(fakeSfvCrc, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(datEntry);

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(romPath, new[] { ".sfc" }, datCache.Object);

            hashes.Should().ContainKey("SFV_CRC32").WhoseValue.Should().Be(fakeSfvCrc);
            hashes.Should().ContainKey("CRC32").WhoseValue.Should().NotBe(fakeSfvCrc);
            hashes.Should().ContainKey("SHA-1").WhoseValue.Should().NotBe("da39a3ee5e6b4b0d3255bfef95601890afd80709");
        }

        [Test]
        public void ComputeStablePositiveInt32_ShouldBeDeterministicPositiveAndNonZero()
        {
            var id1 = UnmanagedDiskScanner.ComputeStablePositiveInt32("1002:1:Super Mario World (USA):Retail");
            var id2 = UnmanagedDiskScanner.ComputeStablePositiveInt32("1002:1:Super Mario World (USA):Retail");
            var other = UnmanagedDiskScanner.ComputeStablePositiveInt32("1002:1:Chrono Trigger (USA):Retail");

            id1.Should().BeGreaterThan(0);
            id1.Should().Be(id2);
            id1.Should().NotBe(other);
        }

        [Test]
        public void Scan_LooseCueAndBinSet_ShouldGroupIntoSingleItemWithCombinedSize()
        {
            var cuePath = Path.Combine(_tempPath, "Panzer Dragoon (USA).cue");
            var binPath = Path.Combine(_tempPath, "Panzer Dragoon (USA).bin");

            var cueContent = "FILE \"Panzer Dragoon (USA).bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n";
            File.WriteAllText(cuePath, cueContent);
            File.WriteAllBytes(binPath, new byte[4096]);

            var expectedSize = new FileInfo(cuePath).Length + new FileInfo(binPath).Length;

            _seriesService.Setup(s => s.GetAllSeries()).Returns(new List<Platform>
            {
                new Platform { Id = 30, Title = "Sega Saturn", CleanTitle = "saturn", TitleSlug = "saturn" }
            });
            _episodeService.Setup(s => s.GetEpisodeBySeries(30)).Returns(new List<Game>
            {
                new Game { Id = 301, Title = "Panzer Dragoon", PlatformId = 30 }
            });

            var results = Subject.Scan(_tempPath);

            results.Should().ContainSingle();
            var item = results.Single();
            item.Path.Should().Be(cuePath);
            item.Size.Should().Be(expectedSize);
        }

        [Test]
        public void ComputeFileOrArchiveHashes_Nested7zInsideZip_And_ZipInside7z_ShouldHashInnerRom()
        {
            const string tiny7zBase64 = "N3q8ryccAAMNfPnNEQAAAAAAAAB8AAAAAAAAAEtTMMAAJxFGq5zdckZaF5///c8gAAEEBgABCREABwsBAAEjAwEBBV0AAIAADAcACAoBVT5cEwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgBuAGUAcwAAABQKAQAmAGLi6X7dARIKAQAmAGLi6X7dARMKAQBx6mLi6X7dARUGAQAggLaBAAA=";
            const string zipInside7zBase64 = "N3q8ryccAAMNsEr9WwAAAAAAAAB9AAAAAAAAAOCPeRUAKBK8YCiX1V06UEW0+OYC1yWvWPLyRREzfeYMUgGmbGRjSdAMCxi/KBBYRNWD/rgXmMmVgMi9VVg19GSxuw2QUnBpCUzbBjDxLf76cHt0rzFF5DNRvzn+AOkAAQQGAAEJWwAHCwEAASMDAQEFXQAAgAAMgI8ACAoBKGeMlwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgB6AGkAcAAAABQKAQBzTZX/H4DdARIKAQArkZP/H4DdARMKAQDZXpb/H4DdARUGAQAggLaBAAA=";

            var rawRomPath = Path.Combine(_tempPath, "TestGame (USA).nes");
            File.WriteAllText(rawRomPath, "NESDATA");
            var expectedHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(rawRomPath, new[] { ".nes" });

            var inner7zPath = Path.Combine(_tempPath, "inner.7z");
            File.WriteAllBytes(inner7zPath, Convert.FromBase64String(tiny7zBase64));

            var zipContaining7z = Path.Combine(_tempPath, "outer_with_7z.zip");
            using (var zip = ZipFile.Open(zipContaining7z, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(inner7zPath, "USA/inner.7z");
            }

            var zipInside7zPath = Path.Combine(_tempPath, "zip_inside.7z");
            File.WriteAllBytes(zipInside7zPath, Convert.FromBase64String(zipInside7zBase64));

            var hashes1 = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipContaining7z, new[] { ".nes" });
            hashes1.Should().ContainKey("CRC32").WhoseValue.Should().Be(expectedHashes["CRC32"]);
            hashes1.Should().ContainKey("SHA-1").WhoseValue.Should().Be(expectedHashes["SHA-1"]);
            hashes1.Should().ContainKey("ROM_NAME").WhoseValue.Should().Be("TestGame (USA).nes");

            var hashes2 = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipInside7zPath, new[] { ".nes" });
            hashes2.Should().ContainKey("CRC32").WhoseValue.Should().Be(expectedHashes["CRC32"]);
            hashes2.Should().ContainKey("SHA-1").WhoseValue.Should().Be(expectedHashes["SHA-1"]);
            hashes2.Should().ContainKey("ROM_NAME").WhoseValue.Should().Be("TestGame (USA).nes");
        }

        [Test]
        public void ComputeFileOrArchiveHashes_7zWithMatchingDatCrc_ShouldUseDatHashesFromHeaderCrc()
        {
            const string tiny7zBase64 = "N3q8ryccAAMNfPnNEQAAAAAAAAB8AAAAAAAAAEtTMMAAJxFGq5zdckZaF5///c8gAAEEBgABCREABwsBAAEjAwEBBV0AAIAADAcACAoBVT5cEwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgBuAGUAcwAAABQKAQAmAGLi6X7dARIKAQAmAGLi6X7dARMKAQBx6mLi6X7dARUGAQAggLaBAAA=";

            var rawRomPath = Path.Combine(_tempPath, "TestGame (USA).nes");
            File.WriteAllText(rawRomPath, "NESDATA");
            var actualHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(rawRomPath, new[] { ".nes" });
            var actualCrc = actualHashes["CRC32"];

            var archivePath = Path.Combine(_tempPath, "TestGame (USA).7z");
            File.WriteAllBytes(archivePath, Convert.FromBase64String(tiny7zBase64));

            var expectedSha1 = "0123456789abcdef0123456789abcdef01234567";
            var expectedMd5 = "fedcba9876543210fedcba9876543210";
            var datEntry = new DatEntry
            {
                GameName = "TestGame (USA)",
                RomName = "TestGame (USA).nes",
                Crc32 = actualCrc,
                Sha1 = expectedSha1,
                Md5 = expectedMd5
            };

            var datCache = new Mock<IDatCacheService>();
            datCache.Setup(d => d.FindBestMatch(actualCrc, null, null, null, null, null)).Returns(datEntry);
            datCache.Setup(d => d.FindByCrc32(actualCrc)).Returns(datEntry);

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(archivePath, new[] { ".nes" }, datCache.Object);

            hashes.Should().ContainKey("CRC32").WhoseValue.Should().Be(actualCrc);
            hashes.Should().ContainKey("SHA-1").WhoseValue.Should().Be(expectedSha1);
            hashes.Should().ContainKey("MD5").WhoseValue.Should().Be(expectedMd5);
            hashes.Should().ContainKey("ROM_NAME").WhoseValue.Should().Be("TestGame (USA).nes");
        }

        [Test]
        public void ComputeFileOrArchiveHashes_MultiFileNonConsoleSpectrumZip_ShouldReturnEmptyHashesEvenOnDatCrcCollision()
        {
            var zipPath = Path.Combine(_tempPath, "@MiSTer Pack Add-on - Spectrum 2020-04-15.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s = zip.CreateEntry("Game1.tap").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("TAP1"));
                }

                using (var s = zip.CreateEntry("Game2.tzx").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("TZX2"));
                }

                using (var s = zip.CreateEntry("Game3.z80").Open())
                {
                    s.Write(Encoding.UTF8.GetBytes("Z803"));
                }
            }

            string collidingCrc;
            using (var readZip = ZipFile.OpenRead(zipPath))
            {
                collidingCrc = readZip.Entries[0].Crc32.ToString("x8").ToLowerInvariant();
            }

            var collidingEntry = new DatEntry
            {
                GameName = "Party Golf (US)",
                RomName = "Party Golf (US).nsp",
                Crc32 = collidingCrc,
                Size = 0
            };

            var datCache = new Mock<IDatCacheService>();
            datCache.Setup(d => d.FindBestMatch(collidingCrc, null, null, null, null, null)).Returns(collidingEntry);
            datCache.Setup(d => d.FindByCrc32(collidingCrc)).Returns(collidingEntry);

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipPath, new[] { ".nes", ".nsp" }, datCache.Object);

            hashes.Should().BeEmpty();
        }

        [Test]
        public void ComputeFileOrArchiveHashes_ZipHeaderCrcWithMismatchedDatSize_ShouldNotCopyDatHashes()
        {
            var payload = Encoding.UTF8.GetBytes("REAL_NES_ROM_BYTES");
            var rawRomPath = Path.Combine(_tempPath, "Real.nes");
            File.WriteAllBytes(rawRomPath, payload);
            var actualHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(rawRomPath, new[] { ".nes" });
            var actualCrc = actualHashes["CRC32"];
            var actualSha1 = actualHashes["SHA-1"];

            var zipPath = Path.Combine(_tempPath, "Colliding.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s = zip.CreateEntry("Real.nes").Open())
                {
                    s.Write(payload);
                }
            }

            var fakeDatEntry = new DatEntry
            {
                GameName = "Wrong Game (USA)",
                RomName = "Wrong Game (USA).nes",
                Crc32 = actualCrc,
                Sha1 = "0123456789abcdef0123456789abcdef01234567",
                Md5 = "fedcba9876543210fedcba9876543210",
                Size = payload.Length + 1024
            };

            var datCache = new Mock<IDatCacheService>();
            datCache.Setup(d => d.FindBestMatch(actualCrc, null, null, null, null, null)).Returns(fakeDatEntry);
            datCache.Setup(d => d.FindByCrc32(actualCrc)).Returns(fakeDatEntry);

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipPath, new[] { ".nes" }, datCache.Object);

            hashes.Should().ContainKey("CRC32").WhoseValue.Should().Be(actualCrc);
            hashes.Should().ContainKey("SHA-1").WhoseValue.Should().Be(actualSha1);
        }
    }
}
