using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Controllarr.Common;
using NLog;

namespace Controllarr.Core.MediaFiles.Disc
{
    public static class DiscSheetHelper
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private static readonly HashSet<string> DiscSheetExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".cue", ".gdi", ".ccd", ".mds"
        };

        private static readonly HashSet<string> CompanionTrackExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".bin", ".img", ".iso", ".raw", ".wav", ".sub", ".mdf"
        };

        private static readonly HashSet<string> FallbackSingleTrackExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".bin", ".img", ".iso"
        };

        private static readonly HashSet<string> AudioTrackExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".wav", ".mp3", ".ogg", ".flac", ".ape", ".pcm"
        };

        private static readonly HashSet<string> Msu1RomExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".sfc", ".smc"
        };

        private static readonly HashSet<string> MdPlusRomExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".md", ".gen", ".smd"
        };

        public static bool IsAudioOnlyCueSheet(string cuePath)
        {
            if (string.IsNullOrWhiteSpace(cuePath) ||
                !string.Equals(Path.GetExtension(cuePath), ".cue", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(cuePath))
            {
                return false;
            }

            var references = ParseTrackReferences(cuePath);
            return references.Count > 0 &&
                   references.All(r => AudioTrackExtensions.Contains(Path.GetExtension(r) ?? string.Empty));
        }

        public static bool IsDiscSheetExtension(string extension)
        {
            return !string.IsNullOrWhiteSpace(extension) && DiscSheetExtensions.Contains(extension);
        }

        public static bool IsCompanionTrackExtension(string extension)
        {
            return !string.IsNullOrWhiteSpace(extension) && CompanionTrackExtensions.Contains(extension);
        }

        private static bool IsLikelyTextDiscSheet(string sheetPath)
        {
            try
            {
                var info = new FileInfo(sheetPath);
                if (!info.Exists || info.Length == 0 || info.Length > 512 * 1024)
                {
                    return false;
                }

                var sampleLen = (int)Math.Min(4096, info.Length);
                var buffer = new byte[sampleLen];
                using var stream = File.OpenRead(sheetPath);
                var read = stream.Read(buffer, 0, sampleLen);
                for (var i = 0; i < read; i++)
                {
                    if (buffer[i] == 0)
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Trace(ex, "Unable to probe disc sheet text header for {0}", sheetPath);
                return false;
            }
        }

        public static List<string> ParseTrackReferences(string sheetPath)
        {
            var references = new List<string>();
            if (string.IsNullOrWhiteSpace(sheetPath) || !File.Exists(sheetPath))
            {
                return references;
            }

            var ext = Path.GetExtension(sheetPath)?.ToLowerInvariant() ?? string.Empty;
            if (ext == ".ccd")
            {
                var baseName = Path.GetFileNameWithoutExtension(sheetPath);
                if (!string.IsNullOrWhiteSpace(baseName))
                {
                    references.Add(baseName + ".img");
                    references.Add(baseName + ".sub");
                }

                return references;
            }

            if (ext == ".mds")
            {
                var baseName = Path.GetFileNameWithoutExtension(sheetPath);
                if (!string.IsNullOrWhiteSpace(baseName))
                {
                    references.Add(baseName + ".mdf");
                }

                return references;
            }

            if ((ext != ".cue" && ext != ".gdi") || !IsLikelyTextDiscSheet(sheetPath))
            {
                return references;
            }

            try
            {
                foreach (var line in File.ReadLines(sheetPath))
                {
                    var trackRef = ext == ".cue"
                        ? TryParseCueFileReference(line)
                        : TryParseGdiFileReference(line);

                    if (!string.IsNullOrWhiteSpace(trackRef))
                    {
                        references.Add(trackRef);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Trace(ex, "Unable to parse track references from {0}", sheetPath);
            }

            return references;
        }

        public static List<string> ParseTrackReferencesFromText(string sheetExtension, string sheetFileName, string content)
        {
            var ext = (sheetExtension ?? Path.GetExtension(sheetFileName) ?? string.Empty).ToLowerInvariant();
            if (ext == ".ccd")
            {
                var baseName = Path.GetFileNameWithoutExtension(sheetFileName);
                return string.IsNullOrWhiteSpace(baseName)
                    ? new List<string>()
                    : new List<string> { baseName + ".img", baseName + ".sub" };
            }

            if (ext == ".mds")
            {
                var baseName = Path.GetFileNameWithoutExtension(sheetFileName);
                return string.IsNullOrWhiteSpace(baseName)
                    ? new List<string>()
                    : new List<string> { baseName + ".mdf" };
            }

            if (string.IsNullOrWhiteSpace(content) || (ext != ".cue" && ext != ".gdi"))
            {
                return new List<string>();
            }

            if (ext == ".gdi")
            {
                var gdiRefs = new List<string>();
                var gdiSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using var reader = new StringReader(content);
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var trackRef = TryParseGdiFileReference(line);
                    if (!string.IsNullOrWhiteSpace(trackRef) && gdiSeen.Add(trackRef))
                    {
                        gdiRefs.Add(trackRef);
                    }
                }

                return gdiRefs;
            }

            var cueBlocks = new List<(string Reference, bool IsDataTrack)>();
            using (var reader = new StringReader(content))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fileRef = TryParseCueFileReference(line);
                    if (!string.IsNullOrWhiteSpace(fileRef))
                    {
                        cueBlocks.Add((fileRef, false));
                        continue;
                    }

                    if (cueBlocks.Count > 0 && IsCueDataTrackLine(line))
                    {
                        var lastIndex = cueBlocks.Count - 1;
                        cueBlocks[lastIndex] = (cueBlocks[lastIndex].Reference, true);
                    }
                }
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dataTracks = new List<string>();
            var otherTracks = new List<string>();
            foreach (var (reference, isDataTrack) in cueBlocks)
            {
                if (!seen.Add(reference))
                {
                    continue;
                }

                if (isDataTrack)
                {
                    dataTracks.Add(reference);
                }
                else
                {
                    otherTracks.Add(reference);
                }
            }

            return dataTracks.Concat(otherTracks).ToList();
        }

        public static List<string> ResolveTrackFiles(string sheetPath)
        {
            var resolved = new List<string>();
            if (string.IsNullOrWhiteSpace(sheetPath) || !File.Exists(sheetPath))
            {
                return resolved;
            }

            var sheetDir = Path.GetDirectoryName(sheetPath);
            if (string.IsNullOrWhiteSpace(sheetDir) || !Directory.Exists(sheetDir))
            {
                return resolved;
            }

            var ext = Path.GetExtension(sheetPath)?.ToLowerInvariant() ?? string.Empty;
            var references = ParseTrackReferences(sheetPath);
            if (references.Count == 0)
            {
                return resolved;
            }

            string[] dirFiles = null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var reference in references)
            {
                var trackPath = ResolveSingleTrackReference(sheetDir, reference, references.Count, ext == ".cue", ref dirFiles);
                if (!string.IsNullOrWhiteSpace(trackPath) && seen.Add(trackPath))
                {
                    resolved.Add(trackPath);
                }
            }

            return resolved;
        }

        public static List<string> FindMissingTrackReferences(string sheetPath)
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(sheetPath) || !File.Exists(sheetPath))
            {
                return missing;
            }

            var sheetDir = Path.GetDirectoryName(sheetPath);
            if (string.IsNullOrWhiteSpace(sheetDir) || !Directory.Exists(sheetDir))
            {
                return missing;
            }

            var ext = Path.GetExtension(sheetPath)?.ToLowerInvariant() ?? string.Empty;
            var references = ParseTrackReferences(sheetPath);
            if (references.Count == 0)
            {
                return missing;
            }

            string[] dirFiles = null;
            foreach (var reference in references)
            {
                var trackPath = ResolveSingleTrackReference(sheetDir, reference, references.Count, ext == ".cue", ref dirFiles);
                if (string.IsNullOrWhiteSpace(trackPath) || !File.Exists(trackPath))
                {
                    missing.Add(reference);
                }
            }

            return missing;
        }

        public static bool TryValidateOrRepairDiscSheet(string sheetPath, out string failureReason)
        {
            failureReason = null;
            if (string.IsNullOrWhiteSpace(sheetPath) ||
                !IsDiscSheetExtension(Path.GetExtension(sheetPath)) ||
                !File.Exists(sheetPath))
            {
                return true;
            }

            RepairSheetInPlaceIfNeeded(sheetPath);

            var ext = Path.GetExtension(sheetPath)?.ToLowerInvariant() ?? string.Empty;
            var references = ParseTrackReferences(sheetPath);
            if ((ext == ".cue" || ext == ".gdi") && references.Count == 0)
            {
                failureReason = $"Incomplete disc sheet ({ext}): sheet contains no valid track references and could not be repaired.";
                return false;
            }

            var missingTracks = FindMissingTrackReferences(sheetPath);
            if (missingTracks.Count > 0)
            {
                var sample = string.Join(", ", missingTracks.Take(5));
                if (missingTracks.Count > 5)
                {
                    sample += $", and {missingTracks.Count - 5} more";
                }

                failureReason = $"Incomplete disc sheet ({ext}): missing {missingTracks.Count} referenced track file(s) ({sample}) and sheet could not be repaired.";
                return false;
            }

            return true;
        }

        public static List<string> ResolveTrackFilesPrioritizingData(string sheetPath)
        {
            if (string.IsNullOrWhiteSpace(sheetPath) || !File.Exists(sheetPath))
            {
                return new List<string>();
            }

            var ext = Path.GetExtension(sheetPath)?.ToLowerInvariant() ?? string.Empty;
            if (ext != ".cue" || !IsLikelyTextDiscSheet(sheetPath))
            {
                return ResolveTrackFiles(sheetPath);
            }

            var sheetDir = Path.GetDirectoryName(sheetPath);
            if (string.IsNullOrWhiteSpace(sheetDir) || !Directory.Exists(sheetDir))
            {
                return new List<string>();
            }

            var cueBlocks = new List<(string Reference, bool IsDataTrack)>();
            try
            {
                foreach (var line in File.ReadLines(sheetPath))
                {
                    var fileRef = TryParseCueFileReference(line);
                    if (!string.IsNullOrWhiteSpace(fileRef))
                    {
                        cueBlocks.Add((fileRef, false));
                        continue;
                    }

                    if (cueBlocks.Count > 0 && IsCueDataTrackLine(line))
                    {
                        var lastIndex = cueBlocks.Count - 1;
                        cueBlocks[lastIndex] = (cueBlocks[lastIndex].Reference, true);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Trace(ex, "Unable to parse prioritized disc tracks from {0}", sheetPath);
            }

            if (cueBlocks.Count == 0)
            {
                return ResolveTrackFiles(sheetPath);
            }

            string[] dirFiles = null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dataTracks = new List<string>();
            var otherTracks = new List<string>();

            foreach (var (reference, isDataTrack) in cueBlocks)
            {
                var trackPath = ResolveSingleTrackReference(sheetDir, reference, cueBlocks.Count, true, ref dirFiles);
                if (!string.IsNullOrWhiteSpace(trackPath) && seen.Add(trackPath))
                {
                    if (isDataTrack)
                    {
                        dataTracks.Add(trackPath);
                    }
                    else
                    {
                        otherTracks.Add(trackPath);
                    }
                }
            }

            return dataTracks.Concat(otherTracks).ToList();
        }

        public static List<CueTrackSlice> ResolveCueTrackSlicesPrioritizingData(string cuePath)
        {
            if (string.IsNullOrWhiteSpace(cuePath) || !File.Exists(cuePath))
            {
                return new List<CueTrackSlice>();
            }

            if (!string.Equals(Path.GetExtension(cuePath), ".cue", StringComparison.OrdinalIgnoreCase) ||
                !IsLikelyTextDiscSheet(cuePath))
            {
                return ResolveTrackFilesPrioritizingData(cuePath)
                    .Where(File.Exists)
                    .Select((path, idx) => new CueTrackSlice(path, idx + 1, false, 0, new FileInfo(path).Length, null))
                    .ToList();
            }

            var sheetDir = Path.GetDirectoryName(cuePath);
            if (string.IsNullOrWhiteSpace(sheetDir) || !Directory.Exists(sheetDir))
            {
                return new List<CueTrackSlice>();
            }

            var parsedFiles = new List<(string Reference, List<ParsedCueTrack> Tracks)>();
            try
            {
                foreach (var rawLine in File.ReadLines(cuePath))
                {
                    var line = rawLine?.Trim();
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    var fileRef = TryParseCueFileReference(line);
                    if (!string.IsNullOrWhiteSpace(fileRef))
                    {
                        parsedFiles.Add((fileRef, new List<ParsedCueTrack>()));
                        continue;
                    }

                    if (parsedFiles.Count == 0)
                    {
                        continue;
                    }

                    var tracks = parsedFiles[parsedFiles.Count - 1].Tracks;
                    var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3 && string.Equals(parts[0], "TRACK", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!int.TryParse(parts[1], out var trackNum))
                        {
                            trackNum = tracks.Count + 1;
                        }

                        var mode = parts[2];
                        var sectorBytes = GetSectorSizeFromCueMode(mode);
                        var isDataTrack = mode.StartsWith("MODE1", StringComparison.OrdinalIgnoreCase) ||
                                          mode.StartsWith("MODE2", StringComparison.OrdinalIgnoreCase);

                        tracks.Add(new ParsedCueTrack
                        {
                            TrackNumber = trackNum,
                            SectorBytes = sectorBytes,
                            IsDataTrack = isDataTrack
                        });
                    }
                    else if (tracks.Count > 0 &&
                             parts.Length >= 3 &&
                             string.Equals(parts[0], "INDEX", StringComparison.OrdinalIgnoreCase) &&
                             TryParseCueTimecodeFrames(parts[2], out var frames))
                    {
                        var currentTrack = tracks[tracks.Count - 1];
                        if (parts[1] == "00")
                        {
                            currentTrack.Index00Frames ??= frames;
                        }
                        else if (parts[1] == "01")
                        {
                            currentTrack.Index01Frames ??= frames;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Trace(ex, "Unable to resolve CUE track slices from {0}", cuePath);
            }

            if (parsedFiles.Count == 0)
            {
                return ResolveTrackFilesPrioritizingData(cuePath)
                    .Where(File.Exists)
                    .Select((path, idx) => new CueTrackSlice(path, idx + 1, false, 0, new FileInfo(path).Length, null))
                    .ToList();
            }

            string[] dirFiles = null;
            var dataSlices = new List<CueTrackSlice>();
            var audioSlices = new List<CueTrackSlice>();
            var totalRefCount = parsedFiles.Count;

            foreach (var (reference, tracks) in parsedFiles)
            {
                var trackPath = ResolveSingleTrackReference(sheetDir, reference, totalRefCount, true, ref dirFiles);
                if (string.IsNullOrWhiteSpace(trackPath) || !File.Exists(trackPath))
                {
                    continue;
                }

                var fileLength = new FileInfo(trackPath).Length;
                if (fileLength <= 0)
                {
                    continue;
                }

                if (tracks.Count <= 1)
                {
                    var singleIsData = tracks.Count == 1 && tracks[0].IsDataTrack;
                    var trackNum = tracks.Count == 1 ? tracks[0].TrackNumber : 1;
                    var slice = new CueTrackSlice(trackPath, trackNum, singleIsData, 0, fileLength, null);
                    (singleIsData ? dataSlices : audioSlices).Add(slice);
                    continue;
                }

                for (var i = 0; i < tracks.Count; i++)
                {
                    var track = tracks[i];
                    var startFrames = track.Index01Frames ?? track.Index00Frames ?? 0;
                    var startOffset = startFrames * track.SectorBytes;
                    if (startOffset < 0 || startOffset >= fileLength)
                    {
                        continue;
                    }

                    var endOffset = fileLength;
                    if (i + 1 < tracks.Count)
                    {
                        var next = tracks[i + 1];
                        var nextBoundaryFrames = next.Index00Frames ?? next.Index01Frames;
                        if (nextBoundaryFrames.HasValue)
                        {
                            var candidateEnd = nextBoundaryFrames.Value * next.SectorBytes;
                            if (candidateEnd > startOffset && candidateEnd <= fileLength)
                            {
                                endOffset = candidateEnd;
                            }
                        }
                    }

                    long? pregapOffset = null;
                    if (track.Index00Frames.HasValue && track.Index00Frames.Value < startFrames)
                    {
                        var candidatePregap = track.Index00Frames.Value * track.SectorBytes;
                        if (candidatePregap >= 0 && candidatePregap < startOffset)
                        {
                            pregapOffset = candidatePregap;
                        }
                    }

                    var length = endOffset - startOffset;
                    if (length <= 0)
                    {
                        continue;
                    }

                    var slice = new CueTrackSlice(trackPath, track.TrackNumber, track.IsDataTrack, startOffset, length, pregapOffset);
                    (track.IsDataTrack ? dataSlices : audioSlices).Add(slice);
                }
            }

            return dataSlices.Concat(audioSlices).ToList();
        }

        private static int GetSectorSizeFromCueMode(string mode)
        {
            if (string.Equals(mode, "MODE1/2048", StringComparison.OrdinalIgnoreCase))
            {
                return 2048;
            }

            if (string.Equals(mode, "MODE2/2336", StringComparison.OrdinalIgnoreCase))
            {
                return 2336;
            }

            return 2352;
        }

        private static bool TryParseCueTimecodeFrames(string timecode, out long totalFrames)
        {
            totalFrames = 0;
            if (string.IsNullOrWhiteSpace(timecode))
            {
                return false;
            }

            var parts = timecode.Trim().Split(':');
            if (parts.Length != 3 ||
                !int.TryParse(parts[0], out var minutes) ||
                !int.TryParse(parts[1], out var seconds) ||
                !int.TryParse(parts[2], out var frames) ||
                minutes < 0 ||
                seconds < 0 ||
                frames < 0)
            {
                return false;
            }

            totalFrames = (((minutes * 60L) + seconds) * 75L) + frames;
            return true;
        }

        private sealed class ParsedCueTrack
        {
            public int TrackNumber { get; set; }
            public int SectorBytes { get; set; }
            public bool IsDataTrack { get; set; }
            public long? Index00Frames { get; set; }
            public long? Index01Frames { get; set; }
        }

        public sealed record CueTrackSlice(
            string FilePath,
            int TrackNumber,
            bool IsDataTrack,
            long StartOffsetBytes,
            long LengthBytes,
            long? PregapStartOffsetBytes);

        private static bool IsCueDataTrackLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            var parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3 && string.Equals(parts[0], "TRACK", StringComparison.OrdinalIgnoreCase))
            {
                var mode = parts[2];
                return mode.StartsWith("MODE1", StringComparison.OrdinalIgnoreCase) ||
                       mode.StartsWith("MODE2", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        public static long GetEffectiveFileSize(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return 0;
            }

            try
            {
                var total = new FileInfo(filePath).Length;
                if (IsDiscSheetExtension(Path.GetExtension(filePath)))
                {
                    foreach (var track in ResolveTrackFiles(filePath))
                    {
                        if (File.Exists(track))
                        {
                            total += new FileInfo(track).Length;
                        }
                    }
                }

                return total;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Trace(ex, "Unable to calculate effective disc size for {0}", filePath);
                return 0;
            }
        }

        public static HashSet<string> FindCompanionTrackFiles(IEnumerable<string> filePaths)
        {
            var companions = new HashSet<string>(PathEqualityComparer.Instance);
            if (filePaths == null)
            {
                return companions;
            }

            var existingFiles = filePaths
                .Where(f => !string.IsNullOrWhiteSpace(f) && File.Exists(f))
                .Distinct(PathEqualityComparer.Instance)
                .ToList();

            var sheets = existingFiles
                .Where(f => IsDiscSheetExtension(Path.GetExtension(f)))
                .OrderBy(f => GetDiscSheetPriority(Path.GetExtension(f)))
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var claimedTracksByFullPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var sheet in sheets)
            {
                var tracks = ResolveTrackFiles(sheet);
                var sharesTracksWithHigherPrioritySheet = false;

                foreach (var track in tracks)
                {
                    if (string.Equals(track, sheet, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    companions.Add(track);
                    var fullTrackPath = Path.GetFullPath(track);
                    if (claimedTracksByFullPath.TryGetValue(fullTrackPath, out var ownerSheet) &&
                        !string.Equals(ownerSheet, sheet, StringComparison.OrdinalIgnoreCase))
                    {
                        sharesTracksWithHigherPrioritySheet = true;
                    }
                    else
                    {
                        claimedTracksByFullPath[fullTrackPath] = sheet;
                    }
                }

                if (sharesTracksWithHigherPrioritySheet)
                {
                    companions.Add(sheet);
                }
            }

            foreach (var dirGroup in existingFiles.GroupBy(f => Path.GetDirectoryName(f) ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                var dirFiles = dirGroup.ToList();
                var hasMsu1Rom = dirFiles.Any(f => Msu1RomExtensions.Contains(Path.GetExtension(f) ?? string.Empty));
                var hasMsuFile = dirFiles.Any(f => string.Equals(Path.GetExtension(f), ".msu", StringComparison.OrdinalIgnoreCase));

                if (hasMsu1Rom && hasMsuFile)
                {
                    foreach (var file in dirFiles)
                    {
                        var ext = Path.GetExtension(file) ?? string.Empty;
                        if (ext.Equals(".msu", StringComparison.OrdinalIgnoreCase) ||
                            ext.Equals(".pcm", StringComparison.OrdinalIgnoreCase) ||
                            ext.Equals(".bml", StringComparison.OrdinalIgnoreCase))
                        {
                            companions.Add(file);
                        }
                    }
                }

                var mdRoms = dirFiles
                    .Where(f => MdPlusRomExtensions.Contains(Path.GetExtension(f) ?? string.Empty))
                    .ToList();
                if (mdRoms.Count > 0)
                {
                    var mdStems = new HashSet<string>(
                        mdRoms.Select(Path.GetFileNameWithoutExtension).Where(s => !string.IsNullOrWhiteSpace(s)),
                        StringComparer.OrdinalIgnoreCase);

                    foreach (var file in dirFiles)
                    {
                        if (!string.Equals(Path.GetExtension(file), ".cue", StringComparison.OrdinalIgnoreCase) ||
                            !IsAudioOnlyCueSheet(file))
                        {
                            continue;
                        }

                        var cueStem = Path.GetFileNameWithoutExtension(file);
                        if (mdRoms.Count == 1 || (!string.IsNullOrWhiteSpace(cueStem) && mdStems.Contains(cueStem)))
                        {
                            companions.Add(file);
                            foreach (var audioTrack in ResolveTrackFiles(file))
                            {
                                companions.Add(audioTrack);
                            }
                        }
                    }
                }
            }

            return companions;
        }

        public static List<string> ResolveRomCompanionFiles(string romPath)
        {
            var companions = new List<string>();
            if (string.IsNullOrWhiteSpace(romPath) || !File.Exists(romPath))
            {
                return companions;
            }

            var romDir = Path.GetDirectoryName(romPath);
            if (string.IsNullOrWhiteSpace(romDir) || !Directory.Exists(romDir))
            {
                return companions;
            }

            var ext = Path.GetExtension(romPath) ?? string.Empty;
            var stem = Path.GetFileNameWithoutExtension(romPath) ?? string.Empty;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dirFiles = Directory.GetFiles(romDir);

            void AddCompanion(string path)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    return;
                }

                var fullPath = Path.GetFullPath(path);
                if (!string.Equals(fullPath, Path.GetFullPath(romPath), StringComparison.OrdinalIgnoreCase) && seen.Add(fullPath))
                {
                    companions.Add(fullPath);
                }
            }

            if (Msu1RomExtensions.Contains(ext))
            {
                var hasMsuFile = dirFiles.Any(f => string.Equals(Path.GetExtension(f), ".msu", StringComparison.OrdinalIgnoreCase));
                if (!hasMsuFile)
                {
                    return companions;
                }

                var snesRomCount = dirFiles.Count(f => Msu1RomExtensions.Contains(Path.GetExtension(f) ?? string.Empty));
                foreach (var file in dirFiles)
                {
                    var fileExt = Path.GetExtension(file) ?? string.Empty;
                    var fileName = Path.GetFileName(file);
                    if (!fileExt.Equals(".msu", StringComparison.OrdinalIgnoreCase) &&
                        !fileExt.Equals(".pcm", StringComparison.OrdinalIgnoreCase) &&
                        !fileExt.Equals(".bml", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (snesRomCount == 1)
                    {
                        AddCompanion(file);
                        continue;
                    }

                    var fileStem = Path.GetFileNameWithoutExtension(file);
                    if ((fileExt.Equals(".msu", StringComparison.OrdinalIgnoreCase) && string.Equals(fileStem, stem, StringComparison.OrdinalIgnoreCase)) ||
                        (fileExt.Equals(".pcm", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(stem) && fileStem.StartsWith(stem + "-", StringComparison.OrdinalIgnoreCase)) ||
                        (fileExt.Equals(".bml", StringComparison.OrdinalIgnoreCase) && (string.Equals(fileStem, stem, StringComparison.OrdinalIgnoreCase) || string.Equals(fileName, "manifest.bml", StringComparison.OrdinalIgnoreCase))))
                    {
                        AddCompanion(file);
                    }
                }

                return companions;
            }

            if (MdPlusRomExtensions.Contains(ext))
            {
                var mdRomCount = dirFiles.Count(f => MdPlusRomExtensions.Contains(Path.GetExtension(f) ?? string.Empty));
                foreach (var file in dirFiles)
                {
                    if (!string.Equals(Path.GetExtension(file), ".cue", StringComparison.OrdinalIgnoreCase) ||
                        !IsAudioOnlyCueSheet(file))
                    {
                        continue;
                    }

                    var cueStem = Path.GetFileNameWithoutExtension(file);
                    if (mdRomCount == 1 || string.Equals(cueStem, stem, StringComparison.OrdinalIgnoreCase))
                    {
                        AddCompanion(file);
                        foreach (var audioTrack in ResolveTrackFiles(file))
                        {
                            AddCompanion(audioTrack);
                        }
                    }
                }
            }

            return companions;
        }

        private static int GetDiscSheetPriority(string extension)
        {
            return extension?.ToLowerInvariant() switch
            {
                ".cue" => 0,
                ".gdi" => 1,
                ".ccd" => 2,
                ".mds" => 3,
                _ => 4
            };
        }

        public static string BuildRenamedTrackFileName(string destBaseName, string sourceTrackPath, int trackIndex, int totalTracks, string sheetExtension = ".cue")
        {
            var trackExt = Path.GetExtension(sourceTrackPath) ?? string.Empty;
            if ((sheetExtension != null && (sheetExtension.Equals(".ccd", StringComparison.OrdinalIgnoreCase) || sheetExtension.Equals(".mds", StringComparison.OrdinalIgnoreCase))) ||
                totalTracks <= 1)
            {
                return destBaseName + trackExt;
            }

            var pad = totalTracks >= 10 ? "D2" : "D1";
            return $"{destBaseName} (Track {trackIndex.ToString(pad)}){trackExt}";
        }

        public static bool NeedsTrackReferenceRewrite(string sheetPath)
        {
            if (string.IsNullOrWhiteSpace(sheetPath) || !File.Exists(sheetPath))
            {
                return false;
            }

            var ext = Path.GetExtension(sheetPath)?.ToLowerInvariant() ?? string.Empty;
            if (ext != ".cue" && ext != ".gdi")
            {
                return false;
            }

            var sheetDir = Path.GetDirectoryName(sheetPath);
            if (string.IsNullOrWhiteSpace(sheetDir) || !Directory.Exists(sheetDir))
            {
                return false;
            }

            var references = ParseTrackReferences(sheetPath);
            if (references.Count == 0)
            {
                return false;
            }

            string[] dirFiles = null;
            foreach (var reference in references)
            {
                if (reference.Contains('/') || reference.Contains('\\'))
                {
                    return true;
                }

                var resolved = ResolveSingleTrackReference(sheetDir, reference, references.Count, ext == ".cue", ref dirFiles);
                if (!string.IsNullOrWhiteSpace(resolved) &&
                    !string.Equals(Path.GetFileName(resolved), reference, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public static string RewriteSheetContent(string sheetPath, IReadOnlyDictionary<string, string> resolvedSourcePathToNewFileName)
        {
            if (string.IsNullOrWhiteSpace(sheetPath) || !File.Exists(sheetPath))
            {
                return string.Empty;
            }

            var rawContent = File.ReadAllText(sheetPath);
            if (resolvedSourcePathToNewFileName == null || resolvedSourcePathToNewFileName.Count == 0)
            {
                return rawContent;
            }

            var ext = Path.GetExtension(sheetPath)?.ToLowerInvariant() ?? string.Empty;
            if (ext != ".cue" && ext != ".gdi")
            {
                return rawContent;
            }

            var sheetDir = Path.GetDirectoryName(sheetPath);
            if (string.IsNullOrWhiteSpace(sheetDir))
            {
                return rawContent;
            }

            var newline = rawContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var hadTrailingNewline = rawContent.EndsWith("\n", StringComparison.Ordinal);
            var lines = rawContent.Replace("\r\n", "\n").Split('\n');
            if (hadTrailingNewline && lines.Length > 0 && lines[lines.Length - 1].Length == 0)
            {
                lines = lines.Take(lines.Length - 1).ToArray();
            }

            var references = ParseTrackReferences(sheetPath);
            string[] dirFiles = null;

            var normalizedMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in resolvedSourcePathToNewFileName)
            {
                normalizedMap[Path.GetFullPath(kvp.Key)] = kvp.Value;
            }

            var outputLines = new List<string>(lines.Length);
            foreach (var line in lines)
            {
                var updatedLine = ext == ".cue"
                    ? RewriteCueLine(line, sheetDir, references.Count, normalizedMap, ref dirFiles)
                    : RewriteGdiLine(line, sheetDir, references.Count, normalizedMap, ref dirFiles);
                outputLines.Add(updatedLine);
            }

            var result = string.Join(newline, outputLines);
            if (hadTrailingNewline)
            {
                result += newline;
            }

            return result;
        }

        public static bool RepairSheetInPlaceIfNeeded(string sheetPath)
        {
            if (!NeedsTrackReferenceRewrite(sheetPath))
            {
                return false;
            }

            var resolvedTracks = ResolveTrackFiles(sheetPath);
            if (resolvedTracks.Count == 0)
            {
                return false;
            }

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var track in resolvedTracks)
            {
                map[track] = Path.GetFileName(track);
            }

            var rewritten = RewriteSheetContent(sheetPath, map);
            if (!string.IsNullOrEmpty(rewritten))
            {
                File.WriteAllText(sheetPath, rewritten, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return true;
            }

            return false;
        }

        private static string TryParseCueFileReference(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return null;
            }

            var trimmed = line.Trim();
            if (!trimmed.StartsWith("FILE", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Length <= 4 ||
                !char.IsWhiteSpace(trimmed[4]))
            {
                return null;
            }

            var rest = trimmed.Substring(4).TrimStart();
            if (rest.StartsWith("\"", StringComparison.Ordinal))
            {
                var endQuote = rest.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    return rest.Substring(1, endQuote - 1);
                }
            }
            else
            {
                var nextSpace = rest.IndexOfAny(new[] { ' ', '\t' });
                return nextSpace > 0 ? rest.Substring(0, nextSpace) : rest;
            }

            return null;
        }

        private static string TryParseGdiFileReference(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return null;
            }

            var trimmed = line.Trim();
            var firstQuote = trimmed.IndexOf('"');
            if (firstQuote >= 0)
            {
                var secondQuote = trimmed.IndexOf('"', firstQuote + 1);
                if (secondQuote > firstQuote + 1)
                {
                    return trimmed.Substring(firstQuote + 1, secondQuote - firstQuote - 1);
                }
            }

            var parts = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 5 && int.TryParse(parts[0], out _))
            {
                return parts[4];
            }

            return null;
        }

        private static string ResolveSingleTrackReference(
            string sheetDir,
            string reference,
            int totalReferenceCount,
            bool isCue,
            ref string[] dirFiles)
        {
            if (string.IsNullOrWhiteSpace(reference))
            {
                return null;
            }

            var normalizedRef = reference.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            var directPath = Path.Combine(sheetDir, normalizedRef);
            if (File.Exists(directPath))
            {
                return Path.GetFullPath(directPath);
            }

            var bareName = Path.GetFileName(reference.Replace('\\', '/'));
            if (!string.IsNullOrWhiteSpace(bareName))
            {
                var barePath = Path.Combine(sheetDir, bareName);
                if (File.Exists(barePath))
                {
                    return Path.GetFullPath(barePath);
                }

                dirFiles ??= Directory.GetFiles(sheetDir);
                var caseInsensitiveMatch = dirFiles.FirstOrDefault(f =>
                    string.Equals(Path.GetFileName(f), bareName, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(caseInsensitiveMatch))
                {
                    return Path.GetFullPath(caseInsensitiveMatch);
                }
            }

            if (isCue && totalReferenceCount == 1)
            {
                dirFiles ??= Directory.GetFiles(sheetDir);
                var candidates = dirFiles.Where(f =>
                    FallbackSingleTrackExtensions.Contains(Path.GetExtension(f) ?? string.Empty)).ToList();
                if (candidates.Count == 1)
                {
                    return Path.GetFullPath(candidates[0]);
                }
            }

            return null;
        }

        private static string RewriteCueLine(
            string line,
            string sheetDir,
            int totalReferenceCount,
            Dictionary<string, string> normalizedMap,
            ref string[] dirFiles)
        {
            var reference = TryParseCueFileReference(line);
            if (string.IsNullOrWhiteSpace(reference))
            {
                return line;
            }

            var resolved = ResolveSingleTrackReference(sheetDir, reference, totalReferenceCount, true, ref dirFiles);
            if (string.IsNullOrWhiteSpace(resolved) || !normalizedMap.TryGetValue(Path.GetFullPath(resolved), out var newFileName))
            {
                return line;
            }

            var fileIdx = line.IndexOf("FILE", StringComparison.OrdinalIgnoreCase);
            if (fileIdx < 0)
            {
                return line;
            }

            var prefix = line.Substring(0, fileIdx + 4);
            var afterFile = line.Substring(fileIdx + 4);
            var trimmedAfter = afterFile.TrimStart();
            var whitespaceLen = afterFile.Length - trimmedAfter.Length;
            var spacer = whitespaceLen > 0 ? afterFile.Substring(0, whitespaceLen) : " ";

            string remainder;
            if (trimmedAfter.StartsWith("\"", StringComparison.Ordinal))
            {
                var endQuote = trimmedAfter.IndexOf('"', 1);
                if (endQuote <= 1)
                {
                    return line;
                }

                remainder = trimmedAfter.Substring(endQuote + 1);
            }
            else
            {
                var nextSpace = trimmedAfter.IndexOfAny(new[] { ' ', '\t' });
                remainder = nextSpace > 0 ? trimmedAfter.Substring(nextSpace) : string.Empty;
            }

            return $"{prefix}{spacer}\"{newFileName}\"{remainder}";
        }

        private static string RewriteGdiLine(
            string line,
            string sheetDir,
            int totalReferenceCount,
            Dictionary<string, string> normalizedMap,
            ref string[] dirFiles)
        {
            var reference = TryParseGdiFileReference(line);
            if (string.IsNullOrWhiteSpace(reference))
            {
                return line;
            }

            var resolved = ResolveSingleTrackReference(sheetDir, reference, totalReferenceCount, false, ref dirFiles);
            if (string.IsNullOrWhiteSpace(resolved) || !normalizedMap.TryGetValue(Path.GetFullPath(resolved), out var newFileName))
            {
                return line;
            }

            var firstQuote = line.IndexOf('"');
            if (firstQuote >= 0)
            {
                var secondQuote = line.IndexOf('"', firstQuote + 1);
                if (secondQuote > firstQuote + 1)
                {
                    return string.Concat(line.AsSpan(0, firstQuote + 1), newFileName, line.AsSpan(secondQuote));
                }
            }

            var formattedName = newFileName.Contains(' ', StringComparison.Ordinal) ? $"\"{newFileName}\"" : newFileName;
            var idx = line.IndexOf(reference, StringComparison.Ordinal);
            if (idx >= 0)
            {
                return string.Concat(line.AsSpan(0, idx), formattedName, line.AsSpan(idx + reference.Length));
            }

            return line;
        }
    }
}
