using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Controllarr.Common.Processes;
using NLog;

namespace Controllarr.Core.MediaFiles.Disc
{
    public enum DiscCompressionFormat
    {
        ChdCd = 0,
        ChdDvd = 1,
        Rvz = 2,
        Xiso = 3,
        Unsupported = 4
    }

    public interface IDiscCompressionService
    {
        bool IsPlatformSupportedForCompression(string platformSlug) => true;
        (string Executable, string Arguments, DiscCompressionFormat Format, string OutputPath) BuildCompressionCommand(string sourcePath, string platformSlug, string explicitOutputPath = null);
        bool CompressDisc(string sourcePath, string platformSlug, out string outputPath, string explicitOutputPath = null);
        (string Executable, string Arguments, string PrimaryOutputPath) BuildDecompressionCommand(string sourcePath, string targetDirectory, string targetFileNameWithoutExtension = null, string platformSlug = null);
        bool DecompressDisc(string sourcePath, string targetDirectory, out string primaryOutputPath, string targetFileNameWithoutExtension = null, string platformSlug = null);
        bool ExtractChdTracksForVerification(string chdPath, string targetDirectory, out string cuePath);
        void GenerateM3uPlaylist(IEnumerable<string> discPaths, string outputM3uPath);
    }

    public class DiscCompressionService : IDiscCompressionService
    {
        private static readonly HashSet<string> RvzPlatforms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "gamecube",
            "nintendo gamecube",
            "gc",
            "wii",
            "nintendo wii"
        };

        private static readonly HashSet<string> DvdPlatforms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ps2",
            "playstation 2",
            "sony playstation 2",
            "psp",
            "playstation portable",
            "sony playstation portable"
        };

        private static readonly Regex CueFileTypeRegex = new Regex(
            @"^\s*FILE\s+(?:""[^""]*""|\S+)\s+(?<type>\S+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> UnsupportedCueAudioTrackTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "MP3",
            "WMA",
            "AAC",
            "M4A",
            "APE"
        };

        private static readonly HashSet<string> XisoPlatforms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "xbox",
            "original xbox",
            "microsoft xbox"
        };

        private static readonly HashSet<string> UnsupportedDiscCompressionPlatforms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wiiu",
            "wii u",
            "nintendo wii u",
            "ps3",
            "playstation 3",
            "sony playstation 3",
            "xbox360",
            "xbox 360",
            "microsoft xbox 360",
            "switch",
            "nintendo switch"
        };

        private static readonly HashSet<string> JaguarCdPlatforms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "jaguarcd",
            "jaguar-cd",
            "atarijaguarcd",
            "atari-jaguar-cd",
            "atari jaguar cd"
        };

        private static readonly SemaphoreSlim CompressionGate = new SemaphoreSlim(1, 1);

        private static int _splitBinSupportState = -1;

        private readonly ConcurrentDictionary<string, bool> _missingToolLogged = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly IProcessProvider _processProvider;
        private readonly Logger _logger;

        public DiscCompressionService(IProcessProvider processProvider, Logger logger)
        {
            _processProvider = processProvider;
            _logger = logger;
        }

        public bool IsPlatformSupportedForCompression(string platformSlug)
        {
            return !UnsupportedDiscCompressionPlatforms.Contains(platformSlug?.Trim() ?? string.Empty);
        }

        public (string Executable, string Arguments, DiscCompressionFormat Format, string OutputPath) BuildCompressionCommand(string sourcePath, string platformSlug, string explicitOutputPath = null)
        {
            var normalizedPlatform = platformSlug?.Trim() ?? string.Empty;

            if (UnsupportedDiscCompressionPlatforms.Contains(normalizedPlatform))
            {
                return (string.Empty, string.Empty, DiscCompressionFormat.Unsupported, sourcePath);
            }

            if (XisoPlatforms.Contains(normalizedPlatform))
            {
                var xisoBase = !string.IsNullOrWhiteSpace(explicitOutputPath) ? explicitOutputPath : sourcePath;
                var xisoOutput = xisoBase.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase)
                    ? xisoBase
                    : Path.ChangeExtension(xisoBase, ".xiso.iso");
                var targetDir = Path.GetDirectoryName(xisoOutput);
                if (string.IsNullOrWhiteSpace(targetDir))
                {
                    targetDir = ".";
                }

                var xisoArgs = $"-r -d \"{targetDir}\" \"{sourcePath}\"";
                return ("extract-xiso", xisoArgs, DiscCompressionFormat.Xiso, xisoOutput);
            }

            if (RvzPlatforms.Contains(normalizedPlatform))
            {
                var rvzOutput = !string.IsNullOrWhiteSpace(explicitOutputPath)
                    ? Path.ChangeExtension(explicitOutputPath, ".rvz")
                    : Path.ChangeExtension(sourcePath, ".rvz");
                var args = $"convert -i \"{sourcePath}\" -o \"{rvzOutput}\" -f rvz -b 131072 -c zstd -l 5";
                return ("dolphin-tool", args, DiscCompressionFormat.Rvz, rvzOutput);
            }

            var chdThreads = GetCompressionThreadLimit();
            var chdOutput = !string.IsNullOrWhiteSpace(explicitOutputPath)
                ? Path.ChangeExtension(explicitOutputPath, ".chd")
                : Path.ChangeExtension(sourcePath, ".chd");
            if (DvdPlatforms.Contains(normalizedPlatform))
            {
                var dvdArgs = $"createdvd -np {chdThreads} -i \"{sourcePath}\" -o \"{chdOutput}\"";
                return ("chdman", dvdArgs, DiscCompressionFormat.ChdDvd, chdOutput);
            }

            var cdArgs = $"createcd -np {chdThreads} -i \"{sourcePath}\" -o \"{chdOutput}\"";
            return ("chdman", cdArgs, DiscCompressionFormat.ChdCd, chdOutput);
        }

        private static bool HasUnsupportedCueAudioTracks(string cuePath, out string unsupportedTrackType)
        {
            unsupportedTrackType = null;
            try
            {
                foreach (var line in File.ReadLines(cuePath))
                {
                    var match = CueFileTypeRegex.Match(line);
                    if (!match.Success)
                    {
                        continue;
                    }

                    var trackType = match.Groups["type"].Value.Trim();
                    if (UnsupportedCueAudioTrackTypes.Contains(trackType))
                    {
                        unsupportedTrackType = trackType.ToUpperInvariant();
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                return false;
            }

            return false;
        }

        internal static int GetCompressionThreadLimit()
        {
            return Math.Max(1, Environment.ProcessorCount / 2);
        }

        public bool CompressDisc(string sourcePath, string platformSlug, out string outputPath, string explicitOutputPath = null)
        {
            var (executable, arguments, format, targetPath) = BuildCompressionCommand(sourcePath, platformSlug, explicitOutputPath);
            outputPath = targetPath;

            if (format == DiscCompressionFormat.Unsupported)
            {
                _logger.Debug("Skipping disc compression for {0}: platform '{1}' does not use CHD/RVZ/XISO disc compression.", sourcePath, platformSlug);
                return false;
            }

            if (format == DiscCompressionFormat.Xiso)
            {
                if (!string.IsNullOrWhiteSpace(sourcePath) &&
                    sourcePath.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.Debug("Skipping extract-xiso rewrite for {0}: file is already in .xiso.iso format.", sourcePath);
                    return false;
                }

                return CompressXboxIsoToXiso(sourcePath, targetPath);
            }

            if (format == DiscCompressionFormat.ChdCd &&
                string.Equals(Path.GetExtension(sourcePath), ".cue", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(sourcePath) &&
                HasUnsupportedCueAudioTracks(sourcePath, out var unsupportedTrackType))
            {
                _logger.Info("Skipping CHD disc compression for {0}: CUE sheet references unsupported {1} audio tracks.", sourcePath, unsupportedTrackType);
                return false;
            }

            if (format == DiscCompressionFormat.ChdCd &&
                DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(sourcePath)) &&
                File.Exists(sourcePath))
            {
                DiscSheetHelper.RepairSheetInPlaceIfNeeded(sourcePath);

                var missingTracks = DiscSheetHelper.FindMissingTrackReferences(sourcePath);
                if (missingTracks.Count > 0)
                {
                    _logger.Warn(
                        "Skipping CHD disc compression for {0}: missing referenced track file(s): {1}.",
                        sourcePath,
                        string.Join(", ", missingTracks));
                    return false;
                }
            }

            CompressionGate.Wait();
            try
            {
                if (!TryStartAndCapture(executable, arguments, sourcePath, out var compressResult))
                {
                    return false;
                }

                if (compressResult == null || compressResult.ExitCode != 0)
                {
                    var errorOutput = FormatProcessOutput(compressResult);
                    var canRetryViaCue = format == DiscCompressionFormat.ChdCd &&
                                         string.Equals(Path.GetExtension(sourcePath), ".iso", StringComparison.OrdinalIgnoreCase) &&
                                         File.Exists(sourcePath);

                    if (!canRetryViaCue)
                    {
                        _logger.Error("Disc compression ({0}) failed for {1} with exit code {2}. Output: {3}", executable, sourcePath, compressResult?.ExitCode, errorOutput);
                        return false;
                    }

                    _logger.Warn("Direct disc compression ({0}) failed for {1} with exit code {2}; retrying via temporary CUE sheet. Output: {3}", executable, sourcePath, compressResult?.ExitCode, errorOutput);

                    if (!TryCompressRawIsoViaCue(sourcePath, targetPath))
                    {
                        return false;
                    }
                }

                if (format == DiscCompressionFormat.ChdCd || format == DiscCompressionFormat.ChdDvd)
                {
                    var verifyResult = _processProvider.StartAndCapture("chdman", $"verify -i \"{outputPath}\"");
                    if (verifyResult == null || verifyResult.ExitCode != 0)
                    {
                        TryDeletePartialOutput(outputPath);

                        var verifyOutput = FormatProcessOutput(verifyResult);
                        _logger.Error("CHD verification failed for {0}. Output: {1}", outputPath, verifyOutput);
                        return false;
                    }

                    if (format == DiscCompressionFormat.ChdCd &&
                        JaguarCdPlatforms.Contains(platformSlug?.Trim() ?? string.Empty) &&
                        !HasJaguarCdSessionMetadata(outputPath))
                    {
                        TryDeletePartialOutput(outputPath);

                        _logger.Error("Jaguar CD CHD {0} is missing required CHSE session metadata (mamedev/mame#15886). Install a post-PR-15886 chdman (e.g. virtualjaguar-libretro jagcd-tools or MAME 0.289+) to compress Jaguar CD discs; keeping original source {1}.", outputPath, sourcePath);
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                CompressionGate.Release();
            }
        }

        private void TryDeletePartialOutput(string outputPath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(outputPath) && File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                _logger.Trace(ex, "Unable to clean up partial compressed output {0}", outputPath);
            }
        }

        private bool HasJaguarCdSessionMetadata(string chdPath)
        {
            if (File.Exists(chdPath) && ChdCdTrackReader.HasSessionMetadata(chdPath))
            {
                return true;
            }

            var infoResult = _processProvider.StartAndCapture("chdman", $"info -i \"{chdPath}\"");
            if (infoResult == null || infoResult.ExitCode != 0)
            {
                return false;
            }

            var infoOutput = FormatProcessOutput(infoResult);
            return infoOutput.Contains("CHSE", StringComparison.OrdinalIgnoreCase) ||
                   infoOutput.Contains("SESSION:2", StringComparison.OrdinalIgnoreCase);
        }

        private bool CompressXboxIsoToXiso(string sourcePath, string targetPath)
        {
            CompressionGate.Wait();
            try
            {
                if (!File.Exists(sourcePath))
                {
                    var targetDir = Path.GetDirectoryName(targetPath);
                    if (string.IsNullOrWhiteSpace(targetDir))
                    {
                        targetDir = ".";
                    }

                    var directResult = _processProvider.StartAndCapture("extract-xiso", $"-r -d \"{targetDir}\" \"{sourcePath}\"");
                    if (directResult == null || directResult.ExitCode != 0)
                    {
                        _logger.Error("Disc compression (extract-xiso) failed for {0} with exit code {1}. Output: {2}", sourcePath, directResult?.ExitCode, FormatProcessOutput(directResult));
                        return false;
                    }

                    return true;
                }

                var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-xiso-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(tempDir);
                    var result = _processProvider.StartAndCapture("extract-xiso", $"-r -d \"{tempDir}\" \"{sourcePath}\"");
                    if (result == null || result.ExitCode != 0)
                    {
                        _logger.Error("Disc compression (extract-xiso) failed for {0} with exit code {1}. Output: {2}", sourcePath, result?.ExitCode, FormatProcessOutput(result));
                        return false;
                    }

                    var expectedFileName = Path.GetFileName(sourcePath);
                    var candidate = Path.Combine(tempDir, expectedFileName);
                    if (!File.Exists(candidate))
                    {
                        candidate = Directory.GetFiles(tempDir, "*.iso", SearchOption.TopDirectoryOnly).FirstOrDefault();
                    }

                    if (string.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate))
                    {
                        _logger.Error("extract-xiso succeeded for {0} but did not produce an output .iso in {1}.", sourcePath, tempDir);
                        return false;
                    }

                    var destDir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrWhiteSpace(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }

                    File.Move(candidate, targetPath, overwrite: true);
                    return true;
                }
                finally
                {
                    if (Directory.Exists(tempDir))
                    {
                        try
                        {
                            Directory.Delete(tempDir, true);
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                        {
                            _logger.Trace(ex, "Unable to clean up Xbox XISO temp directory {0}", tempDir);
                        }
                    }
                }
            }
            finally
            {
                CompressionGate.Release();
            }
        }

        private bool TryCompressRawIsoViaCue(string sourcePath, string targetPath)
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-iso-cue-" + Guid.NewGuid().ToString("N"));

            try
            {
                Directory.CreateDirectory(tempDir);

                var fileLength = new FileInfo(sourcePath).Length;
                var sectorMode = (fileLength > 0 && fileLength % 2352 == 0 && fileLength % 2048 != 0)
                    ? "MODE1/2352"
                    : "MODE1/2048";

                var tempCuePath = Path.Combine(tempDir, "disc.cue");
                var cueContent = string.Join(
                    Environment.NewLine,
                    $"FILE \"{sourcePath}\" BINARY",
                    $"  TRACK 01 {sectorMode}",
                    "    INDEX 01 00:00:00");
                File.WriteAllText(tempCuePath, cueContent);

                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Delete(targetPath);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        _logger.Trace(ex, "Unable to clean up temporary CUE/ISO file {0}", targetPath);
                    }
                }

                var retryResult = _processProvider.StartAndCapture("chdman", $"createcd -i \"{tempCuePath}\" -o \"{targetPath}\" -f");
                if (retryResult == null || retryResult.ExitCode != 0)
                {
                    var retryOutput = FormatProcessOutput(retryResult);
                    _logger.Error("Disc compression fallback (chdman via temporary CUE) failed for {0} with exit code {1}. Output: {2}", sourcePath, retryResult?.ExitCode, retryOutput);
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Disc compression fallback (chdman via temporary CUE) failed for {0}", sourcePath);
                return false;
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        _logger.Trace(ex, "Unable to clean up raw ISO CUE temp directory {0}", tempDir);
                    }
                }
            }
        }

        private static string FormatProcessOutput(ProcessOutput output)
        {
            if (output == null)
            {
                return "(no process output)";
            }

            var lines = (output.Error ?? new List<ProcessOutputLine>())
                .Concat(output.Standard ?? new List<ProcessOutputLine>())
                .Select(l => l?.Content?.Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            if (lines.Count == 0)
            {
                return "(none)";
            }

            var combined = string.Join(" | ", lines);
            return combined.Length > 500 ? string.Concat(combined.AsSpan(0, 500), "...") : combined;
        }

        public (string Executable, string Arguments, string PrimaryOutputPath) BuildDecompressionCommand(
            string sourcePath,
            string targetDirectory,
            string targetFileNameWithoutExtension = null,
            string platformSlug = null)
        {
            var baseName = !string.IsNullOrWhiteSpace(targetFileNameWithoutExtension)
                ? targetFileNameWithoutExtension.Trim()
                : Path.GetFileNameWithoutExtension(sourcePath);

            var ext = Path.GetExtension(sourcePath)?.ToLowerInvariant() ?? string.Empty;

            if (ext == ".rvz")
            {
                var isoOutput = Path.Combine(targetDirectory ?? string.Empty, baseName + ".iso");
                var rvzArgs = $"convert -i \"{sourcePath}\" -o \"{isoOutput}\" -f iso";
                return ("dolphin-tool", rvzArgs, isoOutput);
            }

            var isDvdChd = DvdPlatforms.Contains(platformSlug?.Trim() ?? string.Empty) ||
                           (string.IsNullOrWhiteSpace(platformSlug) &&
                            ChdHeaderReader.TryReadUnitBytes(sourcePath, out var unitBytes) &&
                            unitBytes == 2048);

            if (isDvdChd)
            {
                var dvdIsoOutput = Path.Combine(targetDirectory ?? string.Empty, baseName + ".iso");
                var chdDvdArgs = $"extractdvd -i \"{sourcePath}\" -o \"{dvdIsoOutput}\"";
                return ("chdman", chdDvdArgs, dvdIsoOutput);
            }

            var cueOutput = Path.Combine(targetDirectory ?? string.Empty, baseName + ".cue");
            var isDreamcast = string.Equals(platformSlug?.Trim(), "dreamcast", StringComparison.OrdinalIgnoreCase);
            var binOutput = isDreamcast
                ? Path.Combine(targetDirectory ?? string.Empty, baseName + " (Track %t).bin")
                : Path.Combine(targetDirectory ?? string.Empty, baseName + ".bin");
            var chdExtractArgs = $"extractcd -i \"{sourcePath}\" -o \"{cueOutput}\" -ob \"{binOutput}\"";
            return ("chdman", chdExtractArgs, cueOutput);
        }

        public bool DecompressDisc(
            string sourcePath,
            string targetDirectory,
            out string primaryOutputPath,
            string targetFileNameWithoutExtension = null,
            string platformSlug = null)
        {
            var (executable, arguments, outputPath) = BuildDecompressionCommand(sourcePath, targetDirectory, targetFileNameWithoutExtension, platformSlug);
            primaryOutputPath = outputPath;

            if (!TryStartAndCapture(executable, arguments, sourcePath, out var extractResult))
            {
                return false;
            }

            if (string.Equals(executable, "chdman", StringComparison.OrdinalIgnoreCase) &&
                extractResult != null &&
                extractResult.ExitCode != 0 &&
                RequiresSplitBinTrackTemplate(extractResult) &&
                !arguments.Contains("%t", StringComparison.OrdinalIgnoreCase))
            {
                var baseName = !string.IsNullOrWhiteSpace(targetFileNameWithoutExtension)
                    ? targetFileNameWithoutExtension.Trim()
                    : Path.GetFileNameWithoutExtension(sourcePath);
                var splitBinOutput = Path.Combine(targetDirectory ?? string.Empty, baseName + " (Track %t).bin");
                var retryArgs = $"extractcd -i \"{sourcePath}\" -o \"{outputPath}\" -ob \"{splitBinOutput}\"";
                _logger.Debug("Retrying chdman extractcd with %t track template for {0}.", sourcePath);

                if (!TryStartAndCapture(executable, retryArgs, sourcePath, out extractResult))
                {
                    return false;
                }
            }

            if (extractResult == null || extractResult.ExitCode != 0)
            {
                _logger.Error("Disc extraction ({0}) failed for {1} with exit code {2}", executable, sourcePath, extractResult?.ExitCode);
                return false;
            }

            return true;
        }

        private static bool RequiresSplitBinTrackTemplate(ProcessOutput output)
        {
            return output?.Lines != null &&
                   output.Lines.Any(l => l.Content != null &&
                                         (l.Content.Contains("track number variable", StringComparison.OrdinalIgnoreCase) ||
                                          l.Content.Contains("(%t)", StringComparison.OrdinalIgnoreCase)));
        }

        private bool TryStartAndCapture(string executable, string arguments, string sourcePath, out ProcessOutput result)
        {
            try
            {
                result = _processProvider.StartAndCapture(executable, arguments);
                return true;
            }
            catch (Win32Exception ex)
            {
                if (_missingToolLogged.TryAdd(executable, true))
                {
                    _logger.Warn("Disc compression tool '{0}' is not installed or not on PATH; skipping disc conversion for {1} ({2}).", executable, sourcePath, ex.Message);
                }
                else
                {
                    _logger.Debug("Disc compression tool '{0}' is unavailable; skipping disc conversion for {1}.", executable, sourcePath);
                }

                result = null;
                return false;
            }
        }

        internal static void ResetSplitBinSupportCacheForTests()
        {
            Interlocked.Exchange(ref _splitBinSupportState, -1);
        }

        public bool ExtractChdTracksForVerification(string chdPath, string targetDirectory, out string cuePath)
        {
            cuePath = null;
            if (string.IsNullOrWhiteSpace(chdPath) || string.IsNullOrWhiteSpace(targetDirectory))
            {
                return false;
            }

            cuePath = Path.Combine(targetDirectory, "disc.cue");

            try
            {
                Directory.CreateDirectory(targetDirectory);

                ProcessOutput splitResult = null;
                if (Volatile.Read(ref _splitBinSupportState) != 0)
                {
                    splitResult = _processProvider.StartAndCapture("chdman", $"extractcd -i \"{chdPath}\" -o \"{cuePath}\" -sb");
                    if (splitResult != null && splitResult.ExitCode == 0 && File.Exists(cuePath))
                    {
                        Interlocked.Exchange(ref _splitBinSupportState, 1);
                        return true;
                    }

                    if (RequiresSplitBinTrackTemplate(splitResult))
                    {
                        var splitBinOutput = Path.Combine(targetDirectory, "disc (Track %t).bin");
                        splitResult = _processProvider.StartAndCapture("chdman", $"extractcd -i \"{chdPath}\" -o \"{cuePath}\" -ob \"{splitBinOutput}\" -sb");
                        if (splitResult != null && splitResult.ExitCode == 0 && File.Exists(cuePath))
                        {
                            Interlocked.Exchange(ref _splitBinSupportState, 1);
                            return true;
                        }
                    }

                    if (splitResult?.Lines != null &&
                        splitResult.Lines.Any(l => l.Content != null &&
                            (l.Content.Contains("not valid for this command", StringComparison.OrdinalIgnoreCase) ||
                             l.Content.Contains("unknown option", StringComparison.OrdinalIgnoreCase))))
                    {
                        Interlocked.Exchange(ref _splitBinSupportState, 0);
                    }
                }

                var fallbackResult = _processProvider.StartAndCapture("chdman", $"extractcd -i \"{chdPath}\" -o \"{cuePath}\"");
                if (fallbackResult != null && fallbackResult.ExitCode == 0 && File.Exists(cuePath))
                {
                    return true;
                }

                _logger.Debug("CHD track extraction for verification failed for {0} (split exit: {1}, fallback exit: {2})", chdPath, splitResult?.ExitCode, fallbackResult?.ExitCode);
                return false;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "CHD track extraction for verification failed for {0}", chdPath);
                return false;
            }
        }

        public void GenerateM3uPlaylist(IEnumerable<string> discPaths, string outputM3uPath)
        {
            if (discPaths == null || string.IsNullOrWhiteSpace(outputM3uPath))
            {
                return;
            }

            var sb = new StringBuilder();
            foreach (var path in discPaths)
            {
                if (!string.IsNullOrWhiteSpace(path))
                {
                    sb.AppendLine(Path.GetFileName(path));
                }
            }

            File.WriteAllText(outputM3uPath, sb.ToString());
        }
    }
}
