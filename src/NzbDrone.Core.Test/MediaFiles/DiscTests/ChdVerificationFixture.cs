using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Processes;
using NzbDrone.Core.Dat;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.DiscTests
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
            UnmanagedDiskScanner.ClearUnverifiedChdCache();
        }

        [TearDown]
        public void TearDown()
        {
            UnmanagedDiskScanner.ClearUnverifiedChdCache();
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
                    expectedTrack2Hashes["SHA-256"],
                    null,
                    null))
                .Returns(new DatEntry
                {
                    GameName = "MultiTrack Game (USA)",
                    RomName = "MultiTrack Game (USA) (Track 02).bin",
                    Crc32 = expectedTrack2Hashes["CRC32"],
                    Md5 = expectedTrack2Hashes["MD5"],
                    Sha1 = expectedTrack2Hashes["SHA-1"],
                    Sha256 = expectedTrack2Hashes["SHA-256"]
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
    }
}
