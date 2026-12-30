using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Controllarr.Common.Processes;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.DiscTests
{
    [TestFixture]
    public class ChdVerificationFixture : CoreTest<DiscCompressionService>
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "chd_verify_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            DiscCompressionService.ResetSplitBinSupportCacheForTests();
            UnmanagedDiskScanner.ConfigureUnverifiedChdCachePath(null);
            UnmanagedDiskScanner.ClearUnverifiedChdCache();
            UnmanagedDiskScanner.ConfigureVerifiedChdCachePath(null);
            UnmanagedDiskScanner.ClearVerifiedChdCache();
            FileHashCacheStore.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            UnmanagedDiskScanner.ConfigureUnverifiedChdCachePath(null);
            UnmanagedDiskScanner.ClearUnverifiedChdCache();
            UnmanagedDiskScanner.ConfigureVerifiedChdCachePath(null);
            UnmanagedDiskScanner.ClearVerifiedChdCache();
            FileHashCacheStore.Clear();
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, true);
            }
        }

        [Test]
        public void should_verify_chd_v5_from_header_sha1_without_calling_chdman()
        {
            var rawSha1Bytes = Convert.FromHexString("11223344556677889900aabbccddeeff00112233");
            var dataSha1Bytes = Convert.FromHexString("deadbeefcafebabe0123456789abcdef01234567");
            var chdPath = Path.Combine(_tempRoot, "Shadow of the Colossus (USA).chd");

            var header = new byte[124];
            Encoding.ASCII.GetBytes("MComprHD").CopyTo(header, 0);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 124);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12, 4), 5);
            rawSha1Bytes.CopyTo(header, 64);
            dataSha1Bytes.CopyTo(header, 84);
            File.WriteAllBytes(chdPath, header);

            ChdHeaderReader.TryReadV5Sha1Hashes(chdPath, out var rawSha1, out var dataSha1).Should().BeTrue();
            rawSha1.Should().Be("11223344556677889900aabbccddeeff00112233");
            dataSha1.Should().Be("deadbeefcafebabe0123456789abcdef01234567");

            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(null, null, dataSha1, null, null, null))
                .Returns(new DatEntry
                {
                    GameName = "Shadow of the Colossus (USA)",
                    RomName = "Shadow of the Colossus (USA).iso",
                    Sha1 = dataSha1,
                    Md5 = "0123456789abcdef0123456789abcdef",
                    Sha256 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
                });

            var compressionMock = new Mock<IDiscCompressionService>(MockBehavior.Strict);

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            hashes["SHA-1"].Should().Be(dataSha1);
            hashes["MD5"].Should().Be("0123456789abcdef0123456789abcdef");
            hashes["ROM_NAME"].Should().Be("Shadow of the Colossus (USA).chd");
            compressionMock.VerifyNoOtherCalls();
        }

        [Test]
        public void should_hash_individual_tracks_from_merged_bin_when_cue_defines_multiple_tracks()
        {
            var mergedBinPath = Path.Combine(_tempRoot, "disc.bin");
            var cuePath = Path.Combine(_tempRoot, "disc.cue");

            var track1Audio = new byte[2352 * 10];
            new Random(1).NextBytes(track1Audio);

            var track2Data = new byte[2352 * 5];
            new Random(2).NextBytes(track2Data);

            var merged = new byte[track1Audio.Length + track2Data.Length];
            Buffer.BlockCopy(track1Audio, 0, merged, 0, track1Audio.Length);
            Buffer.BlockCopy(track2Data, 0, merged, track1Audio.Length, track2Data.Length);
            File.WriteAllBytes(mergedBinPath, merged);

            // Track 1 starts at 00:00:00 (frame 0), Track 2 DATA starts at frame 10 (00:00:10)
            File.WriteAllText(cuePath, string.Join(
                "\n",
                "FILE \"disc.bin\" BINARY",
                "  TRACK 01 AUDIO",
                "    INDEX 01 00:00:00",
                "  TRACK 02 MODE1/2352",
                "    INDEX 01 00:00:10"));

            var slices = DiscSheetHelper.ResolveCueTrackSlicesPrioritizingData(cuePath);
            slices.Should().HaveCount(2);
            slices[0].TrackNumber.Should().Be(2);
            slices[0].IsDataTrack.Should().BeTrue();
            slices[0].StartOffsetBytes.Should().Be(track1Audio.Length);
            slices[0].LengthBytes.Should().Be(track2Data.Length);
            slices[1].TrackNumber.Should().Be(1);
            slices[1].IsDataTrack.Should().BeFalse();

            var seedTrack2Path = Path.Combine(_tempRoot, "seed_track2.bin");
            File.WriteAllBytes(seedTrack2Path, track2Data);
            var expectedTrack2Hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(seedTrack2Path);

            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(
                    expectedTrack2Hashes["CRC32"],
                    expectedTrack2Hashes["MD5"],
                    expectedTrack2Hashes["SHA-1"],
                    It.IsAny<string>(),
                    null,
                    null))
                .Returns(new DatEntry
                {
                    GameName = "MultiTrack Game (USA)",
                    RomName = "MultiTrack Game (USA) (Track 02).bin",
                    Crc32 = expectedTrack2Hashes["CRC32"],
                    Md5 = expectedTrack2Hashes["MD5"],
                    Sha1 = expectedTrack2Hashes["SHA-1"],
                    Sha256 = expectedTrack2Hashes.GetValueOrDefault("SHA-256")
                });

            var computedCueHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                cuePath,
                new[] { ".cue" },
                datCacheMock.Object);

            computedCueHashes["CRC32"].Should().Be(expectedTrack2Hashes["CRC32"]);
            computedCueHashes["SHA-1"].Should().Be(expectedTrack2Hashes["SHA-1"]);
            computedCueHashes["MD5"].Should().Be(expectedTrack2Hashes["MD5"]);
        }

        [Test]
        public void should_cache_unsupported_splitbin_flag_and_skip_unchanged_unverified_chd_reextraction()
        {
            var tempDir1 = Path.Combine(_tempRoot, "extract1");
            var tempDir2 = Path.Combine(_tempRoot, "extract2");

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("-sb")), null))
                .Returns(new ProcessOutput
                {
                    ExitCode = 1,
                    Lines = new List<ProcessOutputLine>
                    {
                        new ProcessOutputLine(ProcessOutputLevel.Error, "Error: Option '-sb' not valid for this command")
                    }
                });

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && !a.Contains("-sb")), null))
                .Returns<string, string, System.Collections.Specialized.StringDictionary>((exe, args, env) =>
                {
                    var dir = Directory.Exists(tempDir1) ? tempDir2 : tempDir1;
                    Directory.CreateDirectory(dir);
                    return new ProcessOutput { ExitCode = 1 };
                });

            Subject.ExtractChdTracksForVerification("a.chd", tempDir1, out _);
            Subject.ExtractChdTracksForVerification("b.chd", tempDir2, out _);

            Mocker.GetMock<IProcessProvider>()
                .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("-sb")), null), Times.Once());
            Mocker.GetMock<IProcessProvider>()
                .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && !a.Contains("-sb")), null), Times.Exactly(2));

            var chdPath = Path.Combine(_tempRoot, "UnverifiedGame.chd");
            File.WriteAllBytes(chdPath, new byte[] { 1, 2, 3, 4 });

            var extractCalls = 0;
            var compressionMock = new Mock<IDiscCompressionService>();
            compressionMock
                .Setup(c => c.ExtractChdTracksForVerification(chdPath, It.IsAny<string>(), out It.Ref<string>.IsAny))
                .Returns((string src, string targetDir, out string cueOut) =>
                {
                    extractCalls++;
                    Directory.CreateDirectory(targetDir);
                    File.WriteAllBytes(Path.Combine(targetDir, "disc.bin"), new byte[] { 9, 8, 7, 6 });
                    cueOut = Path.Combine(targetDir, "disc.cue");
                    File.WriteAllText(cueOut, "FILE \"disc.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n");
                    return true;
                });

            var datCacheMock = new Mock<IDatCacheService>();

            var firstHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            var secondHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            firstHashes["INNER_TRACKS_HASHED"].Should().Be("true");
            secondHashes["INNER_TRACKS_HASHED"].Should().Be("true");
            extractCalls.Should().Be(1);

            UnmanagedDiskScanner.ClearUnverifiedChdCache();

            UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            extractCalls.Should().Be(2);
        }

        [Test]
        public void should_verify_cdzl_chd_v5_mode1_raw_and_2048_iso_payload_in_memory_without_calling_chdman()
        {
            var sector0 = BuildValidMode1Sector(0x11, 0x00, 0x02, 0x00, seed: 10);
            var sector1 = BuildValidMode1Sector(0x22, 0x00, 0x02, 0x01, seed: 20);
            var rawTrack = new byte[2352 * 2];
            Buffer.BlockCopy(sector0, 0, rawTrack, 0, 2352);
            Buffer.BlockCopy(sector1, 0, rawTrack, 2352, 2352);

            var iso2048 = new byte[2048 * 2];
            Buffer.BlockCopy(sector0, 16, iso2048, 0, 2048);
            Buffer.BlockCopy(sector1, 16, iso2048, 2048, 2048);

            var expectedRawSha1 = Convert.ToHexString(SHA1.HashData(rawTrack)).ToLowerInvariant();
            var expectedIsoSha1 = Convert.ToHexString(SHA1.HashData(iso2048)).ToLowerInvariant();

            var chdPath = Path.Combine(_tempRoot, "Pretty Soldier SailorMoon S (Japan) (Demo).chd");
            WriteSyntheticUncompressedMapCdzlChd(chdPath, sector0, sector1);

            var compressionMock = new Mock<IDiscCompressionService>(MockBehavior.Strict);

            // Case 1: Match 2352-byte MODE1_RAW Redump-style hash
            var rawDatCache = new Mock<IDatCacheService>();
            rawDatCache
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), expectedRawSha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    GameName = "Test 3DO Game",
                    RomName = "Test 3DO Game.bin",
                    Sha1 = expectedRawSha1
                });

            var rawResult = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                rawDatCache.Object,
                discCompressionService: compressionMock.Object);

            rawResult["SHA-1"].Should().Be(expectedRawSha1);
            rawResult["ROM_NAME"].Should().Be(Path.GetFileName(chdPath));
            compressionMock.VerifyNoOtherCalls();

            // Case 2: Match 2048-byte MODE1 ISO-style hash (e.g. 3DO TOSEC/HTGDB DAT)
            FileHashCacheStore.Clear();
            var isoDatCache = new Mock<IDatCacheService>();
            isoDatCache
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), expectedIsoSha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    GameName = "Test 3DO Game",
                    RomName = "Test 3DO Game.iso",
                    Sha1 = expectedIsoSha1
                });

            var isoResult = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                isoDatCache.Object,
                discCompressionService: compressionMock.Object);

            isoResult["SHA-1"].Should().Be(expectedIsoSha1);
            isoResult["ROM_NAME"].Should().Be(Path.GetFileName(chdPath));
            compressionMock.VerifyNoOtherCalls();
        }

        [Test]
        public void should_match_2048_byte_mode1_iso_dat_entry_from_2352_byte_cue_bin_track()
        {
            var sector0 = BuildValidMode1Sector(0x31, 0x00, 0x02, 0x00, seed: 30);
            var binPath = Path.Combine(_tempRoot, "disc.bin");
            var cuePath = Path.Combine(_tempRoot, "disc.cue");
            File.WriteAllBytes(binPath, sector0);
            File.WriteAllText(cuePath, "FILE \"disc.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n");

            var iso2048 = new byte[2048];
            Buffer.BlockCopy(sector0, 16, iso2048, 0, 2048);
            var expectedIsoSha1 = Convert.ToHexString(SHA1.HashData(iso2048)).ToLowerInvariant();
            var expectedIsoMd5 = Convert.ToHexString(MD5.HashData(iso2048)).ToLowerInvariant();

            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), expectedIsoMd5, expectedIsoSha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    GameName = "3DO Demo",
                    RomName = "3DO Demo.iso",
                    Md5 = expectedIsoMd5,
                    Sha1 = expectedIsoSha1
                });

            var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                cuePath,
                new[] { ".cue" },
                datCacheMock.Object);

            hashes["SHA-1"].Should().Be(expectedIsoSha1);
            hashes["MD5"].Should().Be(expectedIsoMd5);
        }

        [Test]
        public void should_persist_unverified_chd_cache_to_disk_and_clear_on_invalidation()
        {
            var cacheFile = Path.Combine(_tempRoot, "unverified_chd_cache.json");
            UnmanagedDiskScanner.ConfigureUnverifiedChdCachePath(cacheFile);

            var chdPath = Path.Combine(_tempRoot, "UnverifiedDemo.chd");
            File.WriteAllBytes(chdPath, new byte[] { 10, 20, 30, 40 });

            var extractCalls = 0;
            var compressionMock = new Mock<IDiscCompressionService>();
            compressionMock
                .Setup(c => c.ExtractChdTracksForVerification(chdPath, It.IsAny<string>(), out It.Ref<string>.IsAny))
                .Returns((string src, string targetDir, out string cueOut) =>
                {
                    extractCalls++;
                    Directory.CreateDirectory(targetDir);
                    File.WriteAllBytes(Path.Combine(targetDir, "disc.bin"), new byte[] { 1, 2, 3, 4 });
                    cueOut = Path.Combine(targetDir, "disc.cue");
                    File.WriteAllText(cueOut, "FILE \"disc.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n");
                    return true;
                });

            var datCacheMock = new Mock<IDatCacheService>();

            UnmanagedDiskScanner.ComputeFileOrArchiveHashes(chdPath, new[] { ".chd" }, datCacheMock.Object, discCompressionService: compressionMock.Object);
            File.Exists(cacheFile).Should().BeTrue();
            extractCalls.Should().Be(1);

            // Simulate container restart by wiping in-memory cache and reloading from persisted JSON file
            UnmanagedDiskScanner.ReloadUnverifiedChdCacheForTests();
            UnmanagedDiskScanner.ComputeFileOrArchiveHashes(chdPath, new[] { ".chd" }, datCacheMock.Object, discCompressionService: compressionMock.Object);
            extractCalls.Should().Be(1);

            // Simulate DAT catalog update invalidation
            UnmanagedDiskScanner.ClearUnverifiedChdCache();
            File.Exists(cacheFile).Should().BeFalse();

            UnmanagedDiskScanner.ComputeFileOrArchiveHashes(chdPath, new[] { ".chd" }, datCacheMock.Object, discCompressionService: compressionMock.Object);
            extractCalls.Should().Be(2);
        }

        [Test]
        public void should_verify_cdzl_chd_v5_mode2_raw_playstation_in_memory_without_calling_chdman()
        {
            var sector0 = BuildValidMode2Sector(0x11, 0x00, 0x02, 0x00, seed: 101);
            var sector1 = BuildValidMode2Sector(0x22, 0x00, 0x02, 0x01, seed: 202);
            var rawTrack = new byte[2352 * 2];
            Buffer.BlockCopy(sector0, 0, rawTrack, 0, 2352);
            Buffer.BlockCopy(sector1, 0, rawTrack, 2352, 2352);

            var expectedRawSha1 = Convert.ToHexString(SHA1.HashData(rawTrack)).ToLowerInvariant();
            var chdPath = Path.Combine(_tempRoot, "Pocket Fighter (USA).chd");
            WriteSyntheticUncompressedMapCdzlChd(chdPath, sector0, sector1, "TRACK:1 TYPE:MODE2_RAW SUBTYPE:NONE FRAMES:2 PREGAP:0 PGTYPE:MODE2_RAW PGSUB:RW POSTGAP:0");

            var compressionMock = new Mock<IDiscCompressionService>(MockBehavior.Strict);
            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), expectedRawSha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    GameName = "Pocket Fighter (USA)",
                    RomName = "Pocket Fighter (USA) (Track 1).bin",
                    Sha1 = expectedRawSha1
                });

            var result = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            result["SHA-1"].Should().Be(expectedRawSha1);
            result["INNER_TRACKS_HASHED"].Should().Be("true");
            compressionMock.VerifyNoOtherCalls();
        }

        [Test]
        public void should_decode_cdfl_flac_hunk_in_memory_without_calling_chdman()
        {
            const int framesPerHunk = 8;
            var audioFrames = new byte[4 * 2352];
            var track2Sector0 = BuildValidMode1Sector(0x41, 0x00, 0x02, 0x04, seed: 303);
            var track2Sector1 = BuildValidMode1Sector(0x42, 0x00, 0x02, 0x05, seed: 404);
            var track2Data = new byte[2352 * 2];
            Buffer.BlockCopy(track2Sector0, 0, track2Data, 0, 2352);
            Buffer.BlockCopy(track2Sector1, 0, track2Data, 2352, 2352);
            var expectedTrack2Sha1 = Convert.ToHexString(SHA1.HashData(track2Data)).ToLowerInvariant();

            var allBaseSectors = new byte[framesPerHunk * 2352];
            Buffer.BlockCopy(audioFrames, 0, allBaseSectors, 0, audioFrames.Length);
            Buffer.BlockCopy(track2Data, 0, allBaseSectors, 4 * 2352, track2Data.Length);

            var flacHunkPayload = BuildVerbatimFlacHunk(allBaseSectors, framesPerHunk);
            var chdPath = Path.Combine(_tempRoot, "TurboGrafx Sample (Japan).chd");

            WriteSingleHunkV5Chd(
                chdPath,
                0x6364666Cu, // 'cdfl'
                flacHunkPayload,
                (uint)(framesPerHunk * 2448),
                2448,
                (ulong)(framesPerHunk * 2448),
                new[]
                {
                    Encoding.ASCII.GetBytes("TRACK:1 TYPE:AUDIO SUBTYPE:NONE FRAMES:4 PREGAP:0 PGTYPE:VA PGSUB:NONE POSTGAP:0\0"),
                    Encoding.ASCII.GetBytes("TRACK:2 TYPE:MODE1_RAW SUBTYPE:NONE FRAMES:2 PREGAP:0 PGTYPE:MODE1 PGSUB:NONE POSTGAP:0\0")
                });

            var compressionMock = new Mock<IDiscCompressionService>(MockBehavior.Strict);
            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), expectedTrack2Sha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    GameName = "TurboGrafx Sample (Japan)",
                    RomName = "TurboGrafx Sample (Japan) (Track 02).bin",
                    Sha1 = expectedTrack2Sha1
                });

            var result = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            result["SHA-1"].Should().Be(expectedTrack2Sha1);
            result["INNER_TRACKS_HASHED"].Should().Be("true");
            compressionMock.VerifyNoOtherCalls();
        }

        [Test]
        public void should_verify_dvd_chd_v5_unit_2048_in_memory_without_calling_chdman()
        {
            var isoPayload = new byte[4096];
            new Random(505).NextBytes(isoPayload);
            var expectedIsoSha1 = Convert.ToHexString(SHA1.HashData(isoPayload)).ToLowerInvariant();

            byte[] deflated;
            using (var ms = new MemoryStream())
            {
                using (var df = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                {
                    df.Write(isoPayload, 0, isoPayload.Length);
                }

                deflated = ms.ToArray();
            }

            var chdPath = Path.Combine(_tempRoot, "TestDVD (USA).chd");
            WriteSingleHunkV5Chd(
                chdPath,
                0x7A6C6962u, // 'zlib'
                deflated,
                4096,
                2048,
                (ulong)isoPayload.Length,
                metaPayloads: null);

            var compressionMock = new Mock<IDiscCompressionService>(MockBehavior.Strict);
            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), expectedIsoSha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    GameName = "TestDVD (USA)",
                    RomName = "TestDVD (USA).iso",
                    Sha1 = expectedIsoSha1
                });

            var result = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            result["SHA-1"].Should().Be(expectedIsoSha1);
            result["INNER_TRACKS_HASHED"].Should().Be("true");
            compressionMock.VerifyNoOtherCalls();
        }

        [Test]
        public void should_persist_verified_chd_hash_cache_and_verify_from_header_without_reextracting()
        {
            var verifiedCacheFile = Path.Combine(_tempRoot, "verified_chd_cache.json");
            UnmanagedDiskScanner.ConfigureVerifiedChdCachePath(verifiedCacheFile);

            var sector0 = BuildValidMode1Sector(0x55, 0x00, 0x02, 0x00, seed: 606);
            var sector1 = BuildValidMode1Sector(0x66, 0x00, 0x02, 0x01, seed: 707);
            var rawTrack = new byte[2352 * 2];
            Buffer.BlockCopy(sector0, 0, rawTrack, 0, 2352);
            Buffer.BlockCopy(sector1, 0, rawTrack, 2352, 2352);
            var expectedRawSha1 = Convert.ToHexString(SHA1.HashData(rawTrack)).ToLowerInvariant();
            var dataSha1Bytes = Convert.FromHexString("aabbccddeeff00112233445566778899aabbccdd");
            var expectedChdSha1 = "aabbccddeeff00112233445566778899aabbccdd";

            var chdPath = Path.Combine(_tempRoot, "CachedGame (USA).chd");
            WriteSyntheticUncompressedMapCdzlChd(chdPath, sector0, sector1, dataSha1Bytes: dataSha1Bytes);

            var compressionMock = new Mock<IDiscCompressionService>(MockBehavior.Strict);
            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), expectedRawSha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    Id = 12,
                    GameName = "CachedGame (USA)",
                    RomName = "CachedGame (USA).bin",
                    Sha1 = expectedRawSha1
                });

            var first = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            first["SHA-1"].Should().Be(expectedRawSha1);
            first["CHD-SHA1"].Should().Be(expectedChdSha1);
            File.Exists(verifiedCacheFile).Should().BeTrue();
            datCacheMock.Verify(d => d.SaveChdSha1(12, expectedChdSha1), Times.Once());

            // Simulate container restart and truncate CHD file to only its 124-byte header
            // to prove the second scan resolves strictly from header + verified_chd_cache.json
            UnmanagedDiskScanner.ReloadVerifiedChdCacheForTests();
            var headerOnly = File.ReadAllBytes(chdPath)[..124];
            File.WriteAllBytes(chdPath, headerOnly);

            var second = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                datCacheMock.Object,
                discCompressionService: compressionMock.Object);

            second["SHA-1"].Should().Be(expectedRawSha1);
            second["CHD-SHA1"].Should().Be(expectedChdSha1);
            second["INNER_TRACKS_HASHED"].Should().Be("true");
            compressionMock.VerifyNoOtherCalls();
        }

        [Test]
        public void should_invalidate_v1_unverified_chd_cache_entries_without_schema_version()
        {
            var cacheFile = Path.Combine(_tempRoot, "unverified_chd_cache.json");
            var chdPath = Path.Combine(_tempRoot, "StalePlayStation.chd");
            File.WriteAllBytes(chdPath, new byte[] { 1, 2, 3, 4 });
            var info = new FileInfo(chdPath);

            // Legacy v1 format without __schema_version sentinel
            var legacyJson = Newtonsoft.Json.JsonConvert.SerializeObject(new Dictionary<string, object>
            {
                [chdPath] = new { Length = info.Length, LastWriteTicks = info.LastWriteTimeUtc.Ticks }
            });
            File.WriteAllText(cacheFile, legacyJson);

            UnmanagedDiskScanner.ConfigureUnverifiedChdCachePath(cacheFile);

            var extractCalls = 0;
            var compressionMock = new Mock<IDiscCompressionService>();
            compressionMock
                .Setup(c => c.ExtractChdTracksForVerification(chdPath, It.IsAny<string>(), out It.Ref<string>.IsAny))
                .Returns((string src, string targetDir, out string cueOut) =>
                {
                    extractCalls++;
                    cueOut = null;
                    return false;
                });

            UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                chdPath,
                new[] { ".chd" },
                new Mock<IDatCacheService>().Object,
                discCompressionService: compressionMock.Object);

            extractCalls.Should().Be(1);
        }

        private static byte[] BuildValidMode1Sector(byte fill, byte m, byte s, byte f, int seed)
        {
            var sector = new byte[2352];
            sector[0] = 0x00;
            for (var i = 1; i <= 10; i++)
            {
                sector[i] = 0xFF;
            }

            sector[11] = 0x00;
            sector[12] = m;
            sector[13] = s;
            sector[14] = f;
            sector[15] = 0x01; // MODE 1

            new Random(seed).NextBytes(sector.AsSpan(16, 2048));
            sector[2064] = fill;

            // Populate valid ECMA-130 P/Q parity for bytes 12..2075
            var fLut = new byte[256];
            var bLut = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                var j = (i << 1) ^ ((i & 0x80) != 0 ? 0x11D : 0);
                fLut[i] = (byte)j;
                bLut[i ^ j] = (byte)i;
            }

            ComputeEccBlock(sector.AsSpan(12), 86, 24, 2, 86, sector.AsSpan(0x81C), fLut, bLut);
            ComputeEccBlock(sector.AsSpan(12), 52, 43, 86, 88, sector.AsSpan(0x8C8), fLut, bLut);
            return sector;
        }

        private static void ComputeEccBlock(ReadOnlySpan<byte> src, int majorCount, int minorCount, int majorMult, int minorInc, Span<byte> dest, byte[] fLut, byte[] bLut)
        {
            var size = majorCount * minorCount;
            for (var major = 0; major < majorCount; major++)
            {
                var index = ((major >> 1) * majorMult) + (major & 1);
                byte eccA = 0;
                byte eccB = 0;
                for (var minor = 0; minor < minorCount; minor++)
                {
                    var temp = src[index];
                    index += minorInc;
                    if (index >= size)
                    {
                        index -= size;
                    }

                    eccA ^= temp;
                    eccB ^= temp;
                    eccA = fLut[eccA];
                }

                eccA = bLut[fLut[eccA] ^ eccB];
                dest[major] = eccA;
                dest[major + majorCount] = (byte)(eccA ^ eccB);
            }
        }

        private static byte[] BuildValidMode2Sector(byte fill, byte m, byte s, byte f, int seed)
        {
            var sector = new byte[2352];
            sector[0] = 0x00;
            for (var i = 1; i <= 10; i++)
            {
                sector[i] = 0xFF;
            }

            sector[11] = 0x00;
            sector[12] = m;
            sector[13] = s;
            sector[14] = f;
            sector[15] = 0x02; // MODE 2 (CD-ROM XA)

            new Random(seed).NextBytes(sector.AsSpan(16, 2056));
            sector[2072] = fill;

            var fLut = new byte[256];
            var bLut = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                var j = (i << 1) ^ ((i & 0x80) != 0 ? 0x11D : 0);
                fLut[i] = (byte)j;
                bLut[i ^ j] = (byte)i;
            }

            // Mode 2 ECC temporarily zeroes bytes 12..15 (MSF+Mode header)
            Span<byte> savedHeader = stackalloc byte[4];
            sector.AsSpan(12, 4).CopyTo(savedHeader);
            sector.AsSpan(12, 4).Clear();
            ComputeEccBlock(sector.AsSpan(12), 86, 24, 2, 86, sector.AsSpan(0x81C), fLut, bLut);
            ComputeEccBlock(sector.AsSpan(12), 52, 43, 86, 88, sector.AsSpan(0x8C8), fLut, bLut);
            savedHeader.CopyTo(sector.AsSpan(12, 4));
            return sector;
        }

        private static byte[] BuildVerbatimFlacHunk(byte[] bigEndianPcm2352PerFrame, int framesPerHunk)
        {
            var blockSize = framesPerHunk * (2352 / 4);
            var pairCount = blockSize;
            var payload = new MemoryStream();

            // Frame header: sync 0xFFF8 (fixed blocksize), bsCode=7 (16-bit), srCode=9 (44.1kHz), chAssign=1 (L/R), bpsCode=4 (16-bit)
            payload.WriteByte(0xFF);
            payload.WriteByte(0xF8);
            payload.WriteByte(0x79);
            payload.WriteByte(0x18);
            payload.WriteByte(0x00); // UTF-8 sample number 0
            payload.WriteByte((byte)((blockSize - 1) >> 8));
            payload.WriteByte((byte)((blockSize - 1) & 0xFF));
            payload.WriteByte(0x00); // header CRC-8

            // Subframe 0 (Left) VERBATIM: 0x02
            payload.WriteByte(0x02);
            for (var i = 0; i < pairCount; i++)
            {
                var off = i * 4;
                payload.WriteByte(bigEndianPcm2352PerFrame[off]);
                payload.WriteByte(bigEndianPcm2352PerFrame[off + 1]);
            }

            // Subframe 1 (Right) VERBATIM: 0x02
            payload.WriteByte(0x02);
            for (var i = 0; i < pairCount; i++)
            {
                var off = i * 4;
                payload.WriteByte(bigEndianPcm2352PerFrame[off + 2]);
                payload.WriteByte(bigEndianPcm2352PerFrame[off + 3]);
            }

            // Frame CRC-16
            payload.WriteByte(0x00);
            payload.WriteByte(0x00);
            return payload.ToArray();
        }

        private static void WriteSyntheticUncompressedMapCdzlChd(
            string path,
            byte[] sector0,
            byte[] sector1,
            string trackMetadata = "TRACK:1 TYPE:MODE1_RAW SUBTYPE:NONE FRAMES:2 PREGAP:0 PGTYPE:MODE1 PGSUB:RW POSTGAP:0",
            byte[] dataSha1Bytes = null)
        {
            // Uses compressed CHD hunk ('cdzl' with ecc bit set on sector 0) inside a v5 compressed-map container
            const int framesPerHunk = 4;
            const uint hunkBytes = framesPerHunk * 2448;
            var logicalBytes = (ulong)hunkBytes;

            // Build 4-sector base payload: sectors 0 & 1 real data, sectors 2 & 3 padding zeros
            // Zero sync & ECC on sector 0 before compressing to verify ECC restoration in ChdCdTrackReader
            var baseRaw = new byte[framesPerHunk * 2352];
            Buffer.BlockCopy(sector0, 0, baseRaw, 0, 2352);
            Array.Clear(baseRaw, 0, 12);
            Array.Clear(baseRaw, 0x81C, 276);
            Buffer.BlockCopy(sector1, 0, baseRaw, 2352, 2352);

            byte[] compBase;
            using (var ms = new MemoryStream())
            {
                using (var df = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                {
                    df.Write(baseRaw, 0, baseRaw.Length);
                }

                compBase = ms.ToArray();
            }

            // Build cdzl hunk: [1 byte ecc bitmask (bit 0 set)] [2 bytes compLen BE] [compBase] [1 byte dummy subcode]
            var hunkPayload = new byte[1 + 2 + compBase.Length + 1];
            hunkPayload[0] = 0x01; // frame 0 ECC bit set
            hunkPayload[1] = (byte)(compBase.Length >> 8);
            hunkPayload[2] = (byte)(compBase.Length & 0xFF);
            Buffer.BlockCopy(compBase, 0, hunkPayload, 3, compBase.Length);
            hunkPayload[hunkPayload.Length - 1] = 0x00;

            var metaPayload = Encoding.ASCII.GetBytes(trackMetadata + "\0");
            WriteSingleHunkV5Chd(path, 0x63647A6Cu, hunkPayload, hunkBytes, 2448, logicalBytes, new[] { metaPayload }, dataSha1Bytes);
        }

        private static void WriteSingleHunkV5Chd(
            string path,
            uint codecFourCc,
            byte[] hunkPayload,
            uint hunkBytes,
            uint unitBytes,
            ulong logicalBytes,
            byte[][] metaPayloads,
            byte[] dataSha1Bytes = null)
        {
            const ulong hunkDataOffset = 124;
            var hasMeta = metaPayloads != null && metaPayloads.Length > 0;
            var metaOffset = hasMeta ? hunkDataOffset + (ulong)hunkPayload.Length : 0UL;
            var totalMetaBytes = 0UL;
            if (hasMeta)
            {
                foreach (var metaPayload in metaPayloads)
                {
                    totalMetaBytes += 16UL + (ulong)metaPayload.Length;
                }
            }

            var mapOffset = hunkDataOffset + (ulong)hunkPayload.Length + totalMetaBytes;

            // Encode 1-entry v5 compressed map:
            // In RLE tree format (rleBits=4): 16 codes of length 4 -> 0x44 x 8 bytes!
            // Then symbol 0 = 4 bits (0000) + length (16 bits) + crc (16 bits) -> 5 bytes.
            var mapBits = new byte[13];
            for (var i = 0; i < 8; i++)
            {
                mapBits[i] = 0x44;
            }

            var packedLenCrc = (ulong)hunkPayload.Length << 20;
            mapBits[8] = (byte)(packedLenCrc >> 32);
            mapBits[9] = (byte)(packedLenCrc >> 24);
            mapBits[10] = (byte)(packedLenCrc >> 16);
            mapBits[11] = (byte)(packedLenCrc >> 8);
            mapBits[12] = (byte)packedLenCrc;

            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
            var header = new byte[124];
            Encoding.ASCII.GetBytes("MComprHD").CopyTo(header, 0);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 124);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12, 4), 5);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16, 4), codecFourCc);
            BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(32, 8), logicalBytes);
            BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(40, 8), mapOffset);
            BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(48, 8), metaOffset);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(56, 4), hunkBytes);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(60, 4), unitBytes);
            if (dataSha1Bytes != null && dataSha1Bytes.Length == 20)
            {
                dataSha1Bytes.CopyTo(header, 84);
            }

            fs.Write(header);
            fs.Write(hunkPayload);

            if (hasMeta)
            {
                var currentMetaOffset = metaOffset;
                for (var idx = 0; idx < metaPayloads.Length; idx++)
                {
                    var metaPayload = metaPayloads[idx];
                    var nextOffset = idx + 1 < metaPayloads.Length
                        ? currentMetaOffset + 16UL + (ulong)metaPayload.Length
                        : 0UL;

                    var metaHdr = new byte[16];
                    BinaryPrimitives.WriteUInt32BigEndian(metaHdr.AsSpan(0, 4), 0x43485432); // 'CHT2'
                    metaHdr[4] = 0x01;
                    metaHdr[5] = (byte)(metaPayload.Length >> 16);
                    metaHdr[6] = (byte)(metaPayload.Length >> 8);
                    metaHdr[7] = (byte)metaPayload.Length;
                    BinaryPrimitives.WriteUInt64BigEndian(metaHdr.AsSpan(8, 8), nextOffset);
                    fs.Write(metaHdr);
                    fs.Write(metaPayload);

                    currentMetaOffset = nextOffset;
                }
            }

            var mapHdr = new byte[16];
            BinaryPrimitives.WriteUInt32BigEndian(mapHdr.AsSpan(0, 4), (uint)mapBits.Length);
            mapHdr[4] = (byte)(hunkDataOffset >> 40);
            mapHdr[5] = (byte)(hunkDataOffset >> 32);
            mapHdr[6] = (byte)(hunkDataOffset >> 24);
            mapHdr[7] = (byte)(hunkDataOffset >> 16);
            mapHdr[8] = (byte)(hunkDataOffset >> 8);
            mapHdr[9] = (byte)hunkDataOffset;
            mapHdr[12] = 16; // lengthBits
            mapHdr[13] = 4;  // selfBits
            mapHdr[14] = 4;  // parentBits
            fs.Write(mapHdr);
            fs.Write(mapBits);
        }

        [Test]
        public void should_verify_multi_track_chd_against_merged_bin_htgdb_hash_in_memory()
        {
            const int framesPerHunk = 4;
            const uint hunkBytes = framesPerHunk * 2448;
            var chdPath = Path.Combine(_tempRoot, "MergedDisc (Japan) (Prototype).chd");

            var track1AudioLe = new byte[framesPerHunk * 2352];
            new Random(101).NextBytes(track1AudioLe);

            var track1AudioBe = new byte[track1AudioLe.Length];
            for (var i = 0; i + 1 < track1AudioLe.Length; i += 2)
            {
                track1AudioBe[i] = track1AudioLe[i + 1];
                track1AudioBe[i + 1] = track1AudioLe[i];
            }

            var track2Data = new byte[framesPerHunk * 2352];
            new Random(202).NextBytes(track2Data);

            var mergedBin = new byte[track1AudioLe.Length + track2Data.Length];
            Buffer.BlockCopy(track1AudioLe, 0, mergedBin, 0, track1AudioLe.Length);
            Buffer.BlockCopy(track2Data, 0, mergedBin, track1AudioLe.Length, track2Data.Length);
            var expectedMergedSha1 = Convert.ToHexString(SHA1.HashData(mergedBin)).ToLowerInvariant();
            var expectedMergedMd5 = Convert.ToHexString(MD5.HashData(mergedBin)).ToLowerInvariant();

            var hunk0 = new byte[hunkBytes];
            var hunk1 = new byte[hunkBytes];
            for (var f = 0; f < framesPerHunk; f++)
            {
                Buffer.BlockCopy(track1AudioBe, f * 2352, hunk0, f * 2448, 2352);
                Buffer.BlockCopy(track2Data, f * 2352, hunk1, f * 2448, 2352);
            }

            var meta1 = Encoding.ASCII.GetBytes("TRACK:1 TYPE:AUDIO SUBTYPE:NONE FRAMES:4 PREGAP:0 PGTYPE:MODE1 PGSUB:RW POSTGAP:0\0");
            var meta2 = Encoding.ASCII.GetBytes("TRACK:2 TYPE:MODE1_RAW SUBTYPE:NONE FRAMES:4 PREGAP:0 PGTYPE:MODE1 PGSUB:RW POSTGAP:0\0");

            var metaOffset = (ulong)(hunkBytes * 3);
            var mapOffset = metaOffset + (ulong)(16 + meta1.Length + 16 + meta2.Length);

            using (var fs = new FileStream(chdPath, FileMode.Create, FileAccess.Write))
            {
                var header = new byte[124];
                Encoding.ASCII.GetBytes("MComprHD").CopyTo(header, 0);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 124);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12, 4), 5);
                BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(32, 8), (ulong)(hunkBytes * 2));
                BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(40, 8), mapOffset);
                BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(48, 8), metaOffset);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(56, 4), hunkBytes);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(60, 4), 2448);
                fs.Write(header);

                // Pad up to block 1 (offset = hunkBytes)
                fs.Write(new byte[hunkBytes - 124]);
                fs.Write(hunk0); // block 1
                fs.Write(hunk1); // block 2

                var meta1Hdr = new byte[16];
                BinaryPrimitives.WriteUInt32BigEndian(meta1Hdr.AsSpan(0, 4), 0x43485432);
                meta1Hdr[4] = 0x01;
                meta1Hdr[5] = (byte)(meta1.Length >> 16);
                meta1Hdr[6] = (byte)(meta1.Length >> 8);
                meta1Hdr[7] = (byte)meta1.Length;
                BinaryPrimitives.WriteUInt64BigEndian(meta1Hdr.AsSpan(8, 8), metaOffset + 16 + (ulong)meta1.Length);
                fs.Write(meta1Hdr);
                fs.Write(meta1);

                var meta2Hdr = new byte[16];
                BinaryPrimitives.WriteUInt32BigEndian(meta2Hdr.AsSpan(0, 4), 0x43485432);
                meta2Hdr[4] = 0x01;
                meta2Hdr[5] = (byte)(meta2.Length >> 16);
                meta2Hdr[6] = (byte)(meta2.Length >> 8);
                meta2Hdr[7] = (byte)meta2.Length;
                fs.Write(meta2Hdr);
                fs.Write(meta2);

                var mapBytes = new byte[8];
                BinaryPrimitives.WriteUInt32BigEndian(mapBytes.AsSpan(0, 4), 1);
                BinaryPrimitives.WriteUInt32BigEndian(mapBytes.AsSpan(4, 4), 2);
                fs.Write(mapBytes);
            }

            var ok = ChdCdTrackReader.TryHashCdTracks(
                chdPath,
                candidate => candidate.TryGetValue("SHA-1", out var s) && string.Equals(s, expectedMergedSha1, StringComparison.OrdinalIgnoreCase),
                out var matchedHashes,
                out var allDataTracksHashed);

            ok.Should().BeTrue();
            allDataTracksHashed.Should().BeTrue();
            matchedHashes.Should().NotBeNull();
            matchedHashes["SHA-1"].Should().Be(expectedMergedSha1);
            matchedHashes["MD5"].Should().Be(expectedMergedMd5);
        }

        [Test]
        public void should_verify_cue_with_merged_bin_against_full_merged_bin_hash_when_individual_tracks_do_not_match()
        {
            var mergedBinPath = Path.Combine(_tempRoot, "merged_htgdb.bin");
            var cuePath = Path.Combine(_tempRoot, "merged_htgdb.cue");

            var track1Audio = new byte[2352 * 4];
            new Random(303).NextBytes(track1Audio);
            var track2Data = new byte[2352 * 4];
            new Random(404).NextBytes(track2Data);

            var merged = new byte[track1Audio.Length + track2Data.Length];
            Buffer.BlockCopy(track1Audio, 0, merged, 0, track1Audio.Length);
            Buffer.BlockCopy(track2Data, 0, merged, track1Audio.Length, track2Data.Length);
            File.WriteAllBytes(mergedBinPath, merged);

            File.WriteAllText(cuePath, string.Join(
                "\n",
                "FILE \"merged_htgdb.bin\" BINARY",
                "  TRACK 01 AUDIO",
                "    INDEX 01 00:00:00",
                "  TRACK 02 MODE1/2352",
                "    INDEX 01 00:00:04"));

            var expectedMergedHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(mergedBinPath);
            var expectedSha1 = expectedMergedHashes["SHA-1"];
            var expectedMd5 = expectedMergedHashes["MD5"];
            var expectedCrc = expectedMergedHashes["CRC32"];

            var datCacheMock = new Mock<IDatCacheService>();
            datCacheMock
                .Setup(d => d.FindBestMatch(expectedCrc, expectedMd5, expectedSha1, It.IsAny<string>(), null, null))
                .Returns(new DatEntry
                {
                    GameName = "Merged HTGDB Disc (Japan)",
                    RomName = "Merged HTGDB Disc (Japan).bin",
                    Crc32 = expectedCrc,
                    Md5 = expectedMd5,
                    Sha1 = expectedSha1,
                    Sha256 = expectedMergedHashes.GetValueOrDefault("SHA-256")
                });

            var computedCueHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                cuePath,
                new[] { ".cue" },
                datCacheMock.Object);

            computedCueHashes["SHA-1"].Should().Be(expectedSha1);
            computedCueHashes["MD5"].Should().Be(expectedMd5);
            computedCueHashes["CRC32"].Should().Be(expectedCrc);
        }
    }
}
