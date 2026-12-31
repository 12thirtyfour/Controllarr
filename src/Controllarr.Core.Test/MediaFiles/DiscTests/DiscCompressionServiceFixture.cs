using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Processes;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.DiscTests
{
    [TestFixture]
    public class DiscCompressionServiceFixture : CoreTest<DiscCompressionService>
    {
        [SetUp]
        public void ResetStaticCaches()
        {
            DiscCompressionService.ResetSplitBinSupportCacheForTests();
        }

        [Test]
        public void Should_build_chdman_createcd_command_for_ps1()
        {
            var source = Path.Combine("Library", "Final Fantasy VII (USA).cue");
            var (exe, args, format, output) = Subject.BuildCompressionCommand(source, "ps1");

            exe.Should().Be("chdman");
            format.Should().Be(DiscCompressionFormat.ChdCd);
            output.Should().EndWith(".chd");
            args.Should().Contain("createcd");
            args.Should().Contain($"-np {DiscCompressionService.GetCompressionThreadLimit()}");
        }

        [Test]
        public void Should_build_chdman_createdvd_command_for_ps2()
        {
            var source = Path.Combine("Library", "Shadow of the Colossus (USA).iso");
            var (exe, args, format, output) = Subject.BuildCompressionCommand(source, "ps2");

            exe.Should().Be("chdman");
            format.Should().Be(DiscCompressionFormat.ChdDvd);
            output.Should().EndWith(".chd");
            args.Should().Contain("createdvd");
        }

        [Test]
        public void Should_build_dolphin_rvz_command_for_gamecube_and_wii()
        {
            var source = Path.Combine("Library", "Super Smash Bros. Melee (USA).iso");
            var (exe, args, format, output) = Subject.BuildCompressionCommand(source, "gamecube");

            exe.Should().Be("dolphin-tool");
            format.Should().Be(DiscCompressionFormat.Rvz);
            output.Should().EndWith(".rvz");
            args.Should().Contain("-f rvz");
        }

        [Test]
        public void Should_build_chdman_extractcd_command_for_flashcarts_that_do_not_support_chd()
        {
            var source = Path.Combine("Library", "Sega CD", "Sonic CD (USA).chd");
            var targetDir = Path.Combine("SDCard", "Sega CD", "N-S");

            var (exe, args, primaryOutput) = Subject.BuildDecompressionCommand(source, targetDir, "Sonic CD (USA)");

            exe.Should().Be("chdman");
            args.Should().Contain("extractcd");
            args.Should().Contain("-ob");
            primaryOutput.Should().Be(Path.Combine(targetDir, "Sonic CD (USA).cue"));
        }

        [Test]
        public void Should_compress_and_verify_chd_disc_via_process_provider()
        {
            Mocker.GetMock<IProcessProvider>()
                  .Setup(p => p.StartAndCapture(It.IsAny<string>(), It.IsAny<string>(), null))
                  .Returns(new ProcessOutput { ExitCode = 0 });

            var success = Subject.CompressDisc("Metal Gear Solid (USA).cue", "ps1", out var outputPath);

            success.Should().BeTrue();
            outputPath.Should().Be("Metal Gear Solid (USA).chd");
        }

        [Test]
        public void Should_generate_m3u_playlist_with_disc_file_names()
        {
            var tempM3u = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".m3u");

            try
            {
                Subject.GenerateM3uPlaylist(
                    new[]
                    {
                        Path.Combine("PS1", "Final Fantasy VII (USA) (Disc 1).chd"),
                        Path.Combine("PS1", "Final Fantasy VII (USA) (Disc 2).chd")
                    },
                    tempM3u);

                var lines = File.ReadAllLines(tempM3u);
                lines.Should().Equal("Final Fantasy VII (USA) (Disc 1).chd", "Final Fantasy VII (USA) (Disc 2).chd");
            }
            finally
            {
                if (File.Exists(tempM3u))
                {
                    File.Delete(tempM3u);
                }
            }
        }

        [Test]
        public void Should_extract_chd_tracks_using_splitbin_flag_when_supported()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-chd-split-" + Guid.NewGuid().ToString("N"));
            var cuePath = Path.Combine(tempDir, "disc.cue");

            try
            {
                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && a.Contains("-sb")), null))
                    .Returns(() =>
                    {
                        Directory.CreateDirectory(tempDir);
                        File.WriteAllText(cuePath, "FILE \"disc (Track 1).bin\" BINARY\n  TRACK 01 AUDIO\n");
                        return new ProcessOutput { ExitCode = 0 };
                    });

                var result = Subject.ExtractChdTracksForVerification("Game (USA).chd", tempDir, out var resolvedCuePath);

                result.Should().BeTrue();
                resolvedCuePath.Should().Be(cuePath);
                Mocker.GetMock<IProcessProvider>()
                    .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && a.Contains("-sb")), null), Times.Once());
                Mocker.GetMock<IProcessProvider>()
                    .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && !a.Contains("-sb")), null), Times.Never());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_fallback_to_non_splitbin_extractcd_when_splitbin_fails()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-chd-fallback-" + Guid.NewGuid().ToString("N"));
            var cuePath = Path.Combine(tempDir, "disc.cue");

            try
            {
                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && a.Contains("-sb")), null))
                    .Returns(new ProcessOutput { ExitCode = 1 });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && !a.Contains("-sb")), null))
                    .Returns(() =>
                    {
                        Directory.CreateDirectory(tempDir);
                        File.WriteAllText(cuePath, "FILE \"disc.bin\" BINARY\n  TRACK 01 AUDIO\n");
                        return new ProcessOutput { ExitCode = 0 };
                    });

                var result = Subject.ExtractChdTracksForVerification("Game (USA).chd", tempDir, out var resolvedCuePath);

                result.Should().BeTrue();
                resolvedCuePath.Should().Be(cuePath);
                Mocker.GetMock<IProcessProvider>()
                    .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && a.Contains("-sb")), null), Times.Once());
                Mocker.GetMock<IProcessProvider>()
                    .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && !a.Contains("-sb")), null), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_prioritize_data_tracks_over_audio_tracks_in_cue_sheet()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-cue-prio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                var track1 = Path.Combine(tempDir, "Game (Track 1).bin");
                var track2 = Path.Combine(tempDir, "Game (Track 2).bin");
                var track3 = Path.Combine(tempDir, "Game (Track 3).bin");
                var cue = Path.Combine(tempDir, "Game.cue");

                File.WriteAllBytes(track1, new byte[] { 1, 2, 3 });
                File.WriteAllBytes(track2, new byte[] { 4, 5, 6 });
                File.WriteAllBytes(track3, new byte[] { 7, 8, 9 });
                File.WriteAllText(cue, string.Join(
                    "\n",
                    "FILE \"Game (Track 1).bin\" BINARY",
                    "  TRACK 01 AUDIO",
                    "    INDEX 01 00:00:00",
                    "FILE \"Game (Track 2).bin\" BINARY",
                    "  TRACK 02 MODE1/2352",
                    "    INDEX 00 00:00:00",
                    "    INDEX 01 00:02:00",
                    "FILE \"Game (Track 3).bin\" BINARY",
                    "  TRACK 03 AUDIO",
                    "    INDEX 01 00:00:00"));

                var orderedTracks = DiscSheetHelper.ResolveTrackFilesPrioritizingData(cue);

                orderedTracks.Should().Equal(Path.GetFullPath(track2), Path.GetFullPath(track1), Path.GetFullPath(track3));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [TestCase(4096, "MODE1/2048")]
        [TestCase(4704, "MODE1/2352")]
        public void Should_fallback_to_temporary_cue_when_raw_iso_createcd_fails_and_clean_up(int isoSize, string expectedMode)
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-iso-fallback-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var isoPath = Path.Combine(tempDir, "ROBINSONS_REQUEIM.iso");
            var expectedChdPath = Path.Combine(tempDir, "Robinson's Requiem (USA).chd");
            File.WriteAllBytes(isoPath, new byte[isoSize]);

            string capturedCuePath = null;
            string capturedCueContent = null;

            try
            {
                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("createcd ") && a.Contains(isoPath)), null))
                    .Returns(new ProcessOutput
                    {
                        ExitCode = 1,
                        Lines =
                        {
                            new ProcessOutputLine(ProcessOutputLevel.Error, "Error parsing input file")
                        }
                    });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("createcd ") && !a.Contains(isoPath) && a.Contains("disc.cue")), null))
                    .Returns((string exe, string args, System.Collections.Specialized.StringDictionary env) =>
                    {
                        var marker = "createcd -i \"";
                        var start = args.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
                        var end = args.IndexOf("\"", start, StringComparison.Ordinal);
                        capturedCuePath = args.Substring(start, end - start);
                        capturedCueContent = File.ReadAllText(capturedCuePath);
                        File.WriteAllBytes(expectedChdPath, new byte[] { 1, 2, 3 });
                        return new ProcessOutput { ExitCode = 0 };
                    });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", $"verify -i \"{expectedChdPath}\"", null))
                    .Returns(new ProcessOutput { ExitCode = 0 });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", $"info -i \"{expectedChdPath}\"", null))
                    .Returns(new ProcessOutput
                    {
                        ExitCode = 0,
                        Lines = new System.Collections.Generic.List<ProcessOutputLine>
                        {
                            new ProcessOutputLine(ProcessOutputLevel.Standard, "Metadata: Tag='CHSE' Index=0 Length=10 bytes SESSION:2")
                        }
                    });

                var result = Subject.CompressDisc(isoPath, "jaguarcd", out var outputPath, expectedChdPath);

                result.Should().BeTrue();
                outputPath.Should().Be(expectedChdPath);
                capturedCuePath.Should().NotBeNullOrWhiteSpace();
                capturedCueContent.Should().Contain($"FILE \"{isoPath}\" BINARY");
                capturedCueContent.Should().Contain($"TRACK 01 {expectedMode}");
                File.Exists(capturedCuePath).Should().BeFalse();
                Directory.Exists(Path.GetDirectoryName(capturedCuePath)).Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_serialize_concurrent_compress_disc_invocations()
        {
            var activeCount = 0;
            var maxObservedConcurrent = 0;
            var totalInvocations = 0;

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("createcd ")), null))
                .Returns(() =>
                {
                    var current = Interlocked.Increment(ref activeCount);
                    if (current > maxObservedConcurrent)
                    {
                        Interlocked.Exchange(ref maxObservedConcurrent, current);
                    }

                    Thread.Sleep(50);
                    Interlocked.Increment(ref totalInvocations);
                    Interlocked.Decrement(ref activeCount);
                    return new ProcessOutput { ExitCode = 0 };
                });

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("verify ")), null))
                .Returns(new ProcessOutput { ExitCode = 0 });

            var task1 = Task.Run(() => Subject.CompressDisc("Game1 (USA).cue", "segacd", out _));
            var task2 = Task.Run(() => Subject.CompressDisc("Game2 (USA).cue", "segacd", out _));

            Task.WaitAll(task1, task2);

            task1.Result.Should().BeTrue();
            task2.Result.Should().BeTrue();
            totalInvocations.Should().Be(2);
            maxObservedConcurrent.Should().Be(1);
        }

        [Test]
        public void Should_reject_jaguar_cd_chd_when_chdman_omits_chse_session_metadata()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_jagcd_reject_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var sourceCue = Path.Combine(tempDir, "Tempest 2000 (USA).cue");
            var targetChd = Path.Combine(tempDir, "Tempest 2000 (USA).chd");

            try
            {
                File.WriteAllText(sourceCue, "FILE \"track01.bin\" BINARY\n  TRACK 01 AUDIO\n    INDEX 01 00:00:00\n");

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("createcd ")), null))
                    .Returns(() =>
                    {
                        File.WriteAllBytes(targetChd, Array.Empty<byte>());
                        return new ProcessOutput { ExitCode = 0 };
                    });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("verify ")), null))
                    .Returns(new ProcessOutput { ExitCode = 0 });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("info ")), null))
                    .Returns(new ProcessOutput
                    {
                        ExitCode = 0,
                        Lines = new System.Collections.Generic.List<ProcessOutputLine>
                        {
                            new ProcessOutputLine(ProcessOutputLevel.Standard, "Metadata: Tag='CHT2' Index=0 Length=64 bytes")
                        }
                    });

                var success = Subject.CompressDisc(sourceCue, "jaguarcd", out var outputPath);

                success.Should().BeFalse();
                outputPath.Should().Be(targetChd);
                File.Exists(targetChd).Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_accept_jaguar_cd_chd_when_chdman_emits_chse_session_metadata()
        {
            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("createcd ")), null))
                .Returns(new ProcessOutput { ExitCode = 0 });

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("verify ")), null))
                .Returns(new ProcessOutput { ExitCode = 0 });

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("info ")), null))
                .Returns(new ProcessOutput
                {
                    ExitCode = 0,
                    Lines = new System.Collections.Generic.List<ProcessOutputLine>
                    {
                        new ProcessOutputLine(ProcessOutputLevel.Standard, "Metadata: Tag='CHSE' Index=0 Length=10 bytes SESSION:2")
                    }
                });

            var success = Subject.CompressDisc("Tempest 2000 (USA).cue", "jaguarcd", out var outputPath);

            success.Should().BeTrue();
            outputPath.Should().Be("Tempest 2000 (USA).chd");
        }

        [Test]
        public void Should_detect_chse_session_metadata_in_chd_v5_header()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_chse_hdr_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var withChse = Path.Combine(tempDir, "with_chse.chd");
            var withoutChse = Path.Combine(tempDir, "without_chse.chd");

            try
            {
                WriteSyntheticChdV5(withChse, "CHSE", "SESSION:2");
                WriteSyntheticChdV5(withoutChse, "CHT2", "TRACK:1 TYPE:AUDIO SUBTYPE:NONE FRAMES:100");

                ChdCdTrackReader.HasSessionMetadata(withChse).Should().BeTrue();
                ChdCdTrackReader.HasSessionMetadata(withoutChse).Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_build_extract_xiso_command_for_original_xbox()
        {
            var source = Path.Combine("Library", "Xbox", "Halo - Combat Evolved (USA).iso");
            var (exe, args, format, output) = Subject.BuildCompressionCommand(source, "xbox");

            exe.Should().Be("extract-xiso");
            format.Should().Be(DiscCompressionFormat.Xiso);
            output.Should().EndWith(".xiso.iso");
            args.Should().Contain("-r -d ");
        }

        [Test]
        public void Should_rewrite_original_xbox_iso_via_extract_xiso()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_xiso_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var sourceIso = Path.Combine(tempDir, "Halo - Combat Evolved (USA).iso");
            var expectedXiso = Path.Combine(tempDir, "Halo - Combat Evolved (USA).xiso.iso");

            try
            {
                File.WriteAllBytes(sourceIso, new byte[] { 1, 2, 3, 4 });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("extract-xiso", It.Is<string>(a => a.StartsWith("-r -d ")), null))
                    .Returns((string exe, string args, System.Collections.Specialized.StringDictionary env) =>
                    {
                        var start = args.IndexOf("-d \"", StringComparison.Ordinal) + 4;
                        var end = args.IndexOf("\"", start, StringComparison.Ordinal);
                        var outDir = args.Substring(start, end - start);
                        File.WriteAllBytes(Path.Combine(outDir, Path.GetFileName(sourceIso)), new byte[] { 9, 8, 7 });
                        return new ProcessOutput { ExitCode = 0 };
                    });

                var success = Subject.CompressDisc(sourceIso, "xbox", out var outputPath);

                success.Should().BeTrue();
                outputPath.Should().Be(expectedXiso);
                File.Exists(expectedXiso).Should().BeTrue();
                File.ReadAllBytes(expectedXiso).Should().Equal(new byte[] { 9, 8, 7 });
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [TestCase("wiiu")]
        [TestCase("ps3")]
        [TestCase("xbox360")]
        [TestCase("switch")]
        public void Should_skip_disc_compression_for_non_chd_platforms(string platformSlug)
        {
            Subject.IsPlatformSupportedForCompression(platformSlug).Should().BeFalse();

            var (exe, _, format, output) = Subject.BuildCompressionCommand("Game (USA).iso", platformSlug);
            format.Should().Be(DiscCompressionFormat.Unsupported);
            exe.Should().BeEmpty();
            output.Should().Be("Game (USA).iso");

            var success = Subject.CompressDisc("Game (USA).iso", platformSlug, out _);
            success.Should().BeFalse();

            Mocker.GetMock<IProcessProvider>()
                .Verify(p => p.StartAndCapture(It.IsAny<string>(), It.IsAny<string>(), null), Times.Never);
        }

        [Test]
        public void Should_return_false_cleanly_when_dolphin_tool_is_missing()
        {
            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("dolphin-tool", It.IsAny<string>(), null))
                .Throws(new System.ComponentModel.Win32Exception("No such file or directory"));

            var success = Subject.CompressDisc("Twilight Princess (USA).iso", "gamecube", out _);

            success.Should().BeFalse();
        }

        [Test]
        public void Should_skip_cue_sheet_with_unsupported_mp3_audio_tracks_without_invoking_chdman()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_mp3_cue_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var cuePath = Path.Combine(tempDir, "HideTheBaby_EUR (Homebrew).cue");

            try
            {
                File.WriteAllText(
                    cuePath,
                    string.Join(
                        "\n",
                        "FILE \"Track 01.iso\" BINARY",
                        "  TRACK 01 MODE1/2048",
                        "    INDEX 01 00:00:00",
                        "FILE \"Track 02.mp3\" MP3",
                        "  TRACK 02 AUDIO",
                        "    INDEX 01 00:00:00"));

                var success = Subject.CompressDisc(cuePath, "segacd", out _);

                success.Should().BeFalse();
                Mocker.GetMock<IProcessProvider>()
                    .Verify(p => p.StartAndCapture(It.IsAny<string>(), It.IsAny<string>(), null), Times.Never());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_skip_gdi_compression_when_referenced_track_is_missing_without_invoking_chdman()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_missing_gdi_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var gdiPath = Path.Combine(tempDir, "Maken X (USA).gdi");
            var track1Path = Path.Combine(tempDir, "Maken X (USA) (Track 1).bin");

            try
            {
                File.WriteAllBytes(track1Path, new byte[] { 1, 2, 3, 4 });
                File.WriteAllText(
                    gdiPath,
                    string.Join(
                        "\n",
                        "3",
                        "1 0 4 2352 \"Maken X (USA) (Track 1).bin\" 0",
                        "2 450 0 2352 \"Maken X (USA) (Track 2).bin\" 0",
                        "3 45000 4 2352 \"Maken X (USA) (Track 3).bin\" 0"));

                var success = Subject.CompressDisc(gdiPath, "dreamcast", out _);

                success.Should().BeFalse();
                Mocker.GetMock<IProcessProvider>()
                    .Verify(p => p.StartAndCapture(It.IsAny<string>(), It.IsAny<string>(), null), Times.Never());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_repair_gdi_track_reference_mismatch_and_invoke_chdman_when_tracks_exist()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_repair_gdi_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var gdiPath = Path.Combine(tempDir, "Shenmue (Disc 2).gdi");
            var track1Path = Path.Combine(tempDir, "Shenmue (Disc 2) (Track 1).bin");
            var track2Path = Path.Combine(tempDir, "Shenmue (Disc 2) (Track 2).bin");

            try
            {
                File.WriteAllBytes(track1Path, new byte[] { 1, 2, 3, 4 });
                File.WriteAllBytes(track2Path, new byte[] { 5, 6, 7, 8 });
                File.WriteAllText(
                    gdiPath,
                    string.Join(
                        "\n",
                        "2",
                        "1 0 4 2352 \"SubFolder/Shenmue (Disc 2) (Track 1).bin\" 0",
                        "2 450 0 2352 \"SubFolder/Shenmue (Disc 2) (Track 2).bin\" 0"));

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.IsAny<string>(), null))
                    .Returns(new ProcessOutput { ExitCode = 0 });

                var success = Subject.CompressDisc(gdiPath, "dreamcast", out _);

                success.Should().BeTrue();
                var repairedGdi = File.ReadAllText(gdiPath);
                repairedGdi.Should().NotContain("SubFolder/");
                repairedGdi.Should().Contain("\"Shenmue (Disc 2) (Track 1).bin\"");
                repairedGdi.Should().Contain("\"Shenmue (Disc 2) (Track 2).bin\"");
                Mocker.GetMock<IProcessProvider>()
                    .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("createcd")), null), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_use_splitbin_track_template_in_decompression_command_for_dreamcast()
        {
            var source = Path.Combine("Library", "Sega Dreamcast", "Sonic Adventure (USA).chd");
            var targetDir = Path.Combine("Temp", "Dreamcast");

            var (exe, args, primaryOutput) = Subject.BuildDecompressionCommand(source, targetDir, "Sonic Adventure (USA)", "dreamcast");

            exe.Should().Be("chdman");
            args.Should().Contain("extractcd");
            args.Should().Contain("-ob");
            args.Should().Contain("%t");
            primaryOutput.Should().Be(Path.Combine(targetDir, "Sonic Adventure (USA).cue"));
        }

        [Test]
        public void Should_retry_chdman_decompress_with_splitbin_track_template_when_chdman_requires_percent_t()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-chd-retry-" + Guid.NewGuid().ToString("N"));
            var source = Path.Combine(tempDir, "4wheelthunderntscchd.chd");

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && !a.Contains("%t")), null))
                .Returns(new ProcessOutput
                {
                    ExitCode = 1,
                    Lines = new System.Collections.Generic.List<ProcessOutputLine>
                    {
                        new ProcessOutputLine(ProcessOutputLevel.Error, "A track number variable (%t) must be specified in the output bin filename when --splitbin is enabled")
                    }
                });

            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && a.Contains("%t")), null))
                .Returns(new ProcessOutput { ExitCode = 0 });

            var success = Subject.DecompressDisc(source, tempDir, out var primaryOutputPath, "4wheelthunderntscchd");

            success.Should().BeTrue();
            primaryOutputPath.Should().Be(Path.Combine(tempDir, "4wheelthunderntscchd.cue"));
            Mocker.GetMock<IProcessProvider>()
                .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && !a.Contains("%t")), null), Times.Once());
            Mocker.GetMock<IProcessProvider>()
                .Verify(p => p.StartAndCapture("chdman", It.Is<string>(a => a.Contains("extractcd") && a.Contains("%t")), null), Times.Once());
        }

        private static void WriteSyntheticChdV5(string path, string metaTag, string metaPayload)
        {
            var header = new byte[124];
            Encoding.ASCII.GetBytes("MComprHD").CopyTo(header, 0);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 124);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12, 4), 5);
            BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(32, 8), 2448); // LogicalBytes
            BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(40, 8), 124);  // MapOffset
            BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(48, 8), 128);  // MetaOffset
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(56, 4), 2448 * 4); // HunkBytes
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(60, 4), 2448);     // UnitBytes

            var mapPlaceholder = new byte[4];
            var payloadBytes = Encoding.ASCII.GetBytes(metaPayload);
            var metaEntry = new byte[16 + payloadBytes.Length];
            Encoding.ASCII.GetBytes(metaTag).CopyTo(metaEntry, 0);
            metaEntry[4] = 0x01; // flags
            metaEntry[5] = (byte)((payloadBytes.Length >> 16) & 0xFF);
            metaEntry[6] = (byte)((payloadBytes.Length >> 8) & 0xFF);
            metaEntry[7] = (byte)(payloadBytes.Length & 0xFF);
            BinaryPrimitives.WriteUInt64BigEndian(metaEntry.AsSpan(8, 8), 0); // next = 0
            payloadBytes.CopyTo(metaEntry, 16);

            using var fs = File.Create(path);
            fs.Write(header);
            fs.Write(mapPlaceholder);
            fs.Write(metaEntry);
        }

        [Test]
        public void Should_delete_partial_output_when_chdman_verify_fails_in_CompressDisc()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-chd-verify-fail-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var cuePath = Path.Combine(tempDir, "Game.cue");
                var chdPath = Path.Combine(tempDir, "Game.chd");
                File.WriteAllText(cuePath, "FILE \"Game.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n");
                File.WriteAllBytes(Path.Combine(tempDir, "Game.bin"), new byte[64]);

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("createcd")), null))
                    .Callback(() => File.WriteAllBytes(chdPath, new byte[32]))
                    .Returns(new ProcessOutput { ExitCode = 0 });

                Mocker.GetMock<IProcessProvider>()
                    .Setup(p => p.StartAndCapture("chdman", It.Is<string>(a => a.StartsWith("verify")), null))
                    .Returns(new ProcessOutput { ExitCode = 1 });

                var result = Subject.CompressDisc(cuePath, "ps1", out var outputPath);

                result.Should().BeFalse();
                outputPath.Should().Be(chdPath);
                File.Exists(chdPath).Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void Should_detect_dvd_chd_from_unit_bytes_2048_when_platform_slug_is_null()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-chd-dvd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var chdPath = Path.Combine(tempDir, "DvdGame.chd");
                var header = new byte[124];
                Encoding.ASCII.GetBytes("MComprHD").CopyTo(header, 0);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 124);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12, 4), 5);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(60, 4), 2048);
                File.WriteAllBytes(chdPath, header);

                var (exe, args, primaryOutput) = Subject.BuildDecompressionCommand(chdPath, tempDir, "DvdGame", null);

                exe.Should().Be("chdman");
                args.Should().Contain("extractdvd");
                primaryOutput.Should().Be(Path.Combine(tempDir, "DvdGame.iso"));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }
    }
}
