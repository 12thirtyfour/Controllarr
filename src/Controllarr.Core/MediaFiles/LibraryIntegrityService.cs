using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Common.Processes;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using Controllarr.Core.ProgressMessaging;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public enum LibraryIntegrityIssueType
    {
        Missing,
        HashMismatch,
        CorruptedContainer,
        MislinkedRepaired
    }

    public class LibraryIntegrityIssue
    {
        public int PlatformId { get; set; }
        public string PlatformTitle { get; set; }
        public int RomFileId { get; set; }
        public string FullPath { get; set; }
        public LibraryIntegrityIssueType IssueType { get; set; }
        public string Message { get; set; }
    }

    public class LibraryIntegrityReport
    {
        public DateTime CheckedAtUtc { get; set; }
        public int TotalFiles { get; set; }
        public int VerifiedCount { get; set; }
        public int SkippedCount { get; set; }
        public int MissingCount { get; set; }
        public int CorruptedCount { get; set; }
        public int RepairedCount { get; set; }
        public List<LibraryIntegrityIssue> Issues { get; set; } = new List<LibraryIntegrityIssue>();
    }

    public interface ILibraryIntegrityService
    {
        LibraryIntegrityReport LastReport { get; }
        LibraryIntegrityReport VerifyLibrary(int? platformId = null);
    }

    public class LibraryIntegrityService : ILibraryIntegrityService, IExecute<LibraryIntegrityCheckCommand>
    {
        private readonly IPlatformService _platformService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDiskProvider _diskProvider;
        private readonly IProcessProvider _processProvider;
        private readonly IGameService _gameService;
        private readonly IDatCacheService _datCacheService;
        private readonly IMoveRomFiles _romFileMovingService;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IRomIntakePipeline _romIntakePipeline;
        private readonly Logger _logger;
        private readonly object _reportLock = new object();
        private LibraryIntegrityReport _lastReport;

        public LibraryIntegrityService(
            IPlatformService platformService,
            IMediaFileService mediaFileService,
            IDiskProvider diskProvider,
            IProcessProvider processProvider,
            Logger logger,
            IRomIntakePipeline romIntakePipeline,
            IGameService gameService = null,
            IDatCacheService datCacheService = null,
            IMoveRomFiles romFileMovingService = null,
            IFileHashCacheService fileHashCacheService = null)
        {
            Ensure.That(romIntakePipeline, () => romIntakePipeline).IsNotNull();

            _platformService = platformService;
            _mediaFileService = mediaFileService;
            _diskProvider = diskProvider;
            _processProvider = processProvider;
            _logger = logger;
            _romIntakePipeline = romIntakePipeline;
            _gameService = gameService;
            _datCacheService = datCacheService;
            _romFileMovingService = romFileMovingService;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
        }

        public LibraryIntegrityReport LastReport
        {
            get
            {
                lock (_reportLock)
                {
                    return _lastReport;
                }
            }
        }

        public void Execute(LibraryIntegrityCheckCommand message)
        {
            VerifyLibrary(message?.PlatformId);
        }

        public LibraryIntegrityReport VerifyLibrary(int? platformId = null)
        {
            var report = new LibraryIntegrityReport
            {
                CheckedAtUtc = DateTime.UtcNow
            };

            var platforms = platformId.HasValue
                ? new List<Platform> { _platformService.GetSeries(platformId.Value) }.Where(p => p != null).ToList()
                : (_platformService.GetAllSeries() ?? new List<Platform>());

            foreach (var platform in platforms)
            {
                ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(platform.Path))
                {
                    continue;
                }

                var romFiles = _mediaFileService.GetFilesBySeries(platform.Id) ?? new List<RomFile>();
                var platformGames = _gameService?.GetEpisodeBySeries(platform.Id) ?? new List<Game>();
                var gamesByFileId = platformGames
                    .Where(g => g.RomFileId > 0)
                    .ToLookup(g => g.RomFileId);
                var mislinkedRepairs = new List<(RomFile RomFile, List<Game> LinkedGames, Game TargetGame, DatEntry DatEntry)>();

                foreach (var romFile in romFiles)
                {
                    ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

                    if (string.IsNullOrWhiteSpace(romFile.RelativePath))
                    {
                        continue;
                    }

                    report.TotalFiles++;
                    var fullPath = Path.Combine(platform.Path, romFile.RelativePath);

                    if (!_diskProvider.FileExists(fullPath))
                    {
                        report.MissingCount++;
                        report.Issues.Add(new LibraryIntegrityIssue
                        {
                            PlatformId = platform.Id,
                            PlatformTitle = platform.Title,
                            RomFileId = romFile.Id,
                            FullPath = fullPath,
                            IssueType = LibraryIntegrityIssueType.Missing,
                            Message = $"File missing from disk: {fullPath}"
                        });
                        continue;
                    }

                    var ext = Path.GetExtension(fullPath);
                    var isFileCorrupt = false;
                    var countedThisFile = false;

                    if (string.Equals(ext, ".chd", StringComparison.OrdinalIgnoreCase))
                    {
                        var chdStatus = VerifyChdContainer(fullPath, out var chdError);
                        if (chdStatus == false)
                        {
                            isFileCorrupt = true;
                            countedThisFile = true;
                            report.CorruptedCount++;
                            report.Issues.Add(new LibraryIntegrityIssue
                            {
                                PlatformId = platform.Id,
                                PlatformTitle = platform.Title,
                                RomFileId = romFile.Id,
                                FullPath = fullPath,
                                IssueType = LibraryIntegrityIssueType.CorruptedContainer,
                                Message = chdError
                            });
                            _logger.Warn("Library integrity check failed for CHD '{0}': {1}", fullPath, chdError);
                        }
                        else if (chdStatus == true)
                        {
                            countedThisFile = true;
                            report.VerifiedCount++;
                        }
                    }
                    else if (string.Equals(ext, ".rvz", StringComparison.OrdinalIgnoreCase))
                    {
                        var rvzStatus = VerifyRvzContainer(fullPath, out var rvzError);
                        if (rvzStatus == false)
                        {
                            isFileCorrupt = true;
                            countedThisFile = true;
                            report.CorruptedCount++;
                            report.Issues.Add(new LibraryIntegrityIssue
                            {
                                PlatformId = platform.Id,
                                PlatformTitle = platform.Title,
                                RomFileId = romFile.Id,
                                FullPath = fullPath,
                                IssueType = LibraryIntegrityIssueType.CorruptedContainer,
                                Message = rvzError
                            });
                            _logger.Warn("Library integrity check failed for RVZ '{0}': {1}", fullPath, rvzError);
                        }
                        else if (rvzStatus == true)
                        {
                            countedThisFile = true;
                            report.VerifiedCount++;
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(romFile.ReleaseHash))
                    {
                        if (VerifyFileHashMatches(fullPath, romFile.ReleaseHash, out var actualHash))
                        {
                            countedThisFile = true;
                            report.VerifiedCount++;
                        }
                        else
                        {
                            isFileCorrupt = true;
                            countedThisFile = true;
                            report.CorruptedCount++;
                            var message = $"Hash mismatch (expected {romFile.ReleaseHash}, got {actualHash ?? "unreadable"})";
                            report.Issues.Add(new LibraryIntegrityIssue
                            {
                                PlatformId = platform.Id,
                                PlatformTitle = platform.Title,
                                RomFileId = romFile.Id,
                                FullPath = fullPath,
                                IssueType = LibraryIntegrityIssueType.HashMismatch,
                                Message = message
                            });
                            _logger.Warn("Bit-rot / hash mismatch detected for '{0}': {1}", fullPath, message);
                        }
                    }

                    var datMatched = false;
                    if (!isFileCorrupt && _datCacheService != null && platformGames.Count > 0)
                    {
                        var shouldSkipLargeLooseFile = false;
                        if (!string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(ext, ".chd", StringComparison.OrdinalIgnoreCase))
                        {
                            var fileInfo = new FileInfo(fullPath);
                            shouldSkipLargeLooseFile = fileInfo.Exists &&
                                                       fileInfo.Length > 512L * 1024 * 1024 &&
                                                       !(_fileHashCacheService != null &&
                                                         _fileHashCacheService.TryGet(fullPath, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, false, out var cachedLarge) &&
                                                         cachedLarge != null &&
                                                         cachedLarge.Count > 0);
                        }

                        if (!shouldSkipLargeLooseFile)
                        {
                            var candidate = _romIntakePipeline.IdentifyFile(
                                fullPath,
                                new RomIntakeContext
                                {
                                    PreferredPlatform = platform,
                                    CheckLibraryDuplicates = false,
                                    AllowDiscConversionVerification = false
                                });

                            if (candidate != null && RomHashHelper.HasAnyComputedHash(candidate.Hashes))
                            {
                                var verifiedHash = !string.IsNullOrWhiteSpace(candidate.Sha1)
                                    ? candidate.Sha1
                                    : (!string.IsNullOrWhiteSpace(candidate.ChdSha1) ? candidate.ChdSha1 : candidate.Crc32);
                                if (string.IsNullOrWhiteSpace(romFile.ReleaseHash) && !string.IsNullOrWhiteSpace(verifiedHash))
                                {
                                    romFile.ReleaseHash = verifiedHash;
                                    _mediaFileService.Update(romFile);
                                }

                                if (candidate.DatEntry != null)
                                {
                                    datMatched = true;
                                    var linkedGames = gamesByFileId[romFile.Id].ToList();
                                    var datTitles = BuildDatTitleSet(candidate.DatEntry);
                                    if (linkedGames.Count > 0 && datTitles.Count > 0 && !linkedGames.Any(g => DoesGameMatchDatTitles(g, datTitles)))
                                    {
                                        var targetGame = ResolveTargetGameForDatEntry(platformGames, candidate.DatEntry, datTitles);
                                        mislinkedRepairs.Add((romFile, linkedGames, targetGame, candidate.DatEntry));
                                    }
                                }
                            }
                        }
                    }

                    if (!countedThisFile)
                    {
                        if (datMatched)
                        {
                            report.VerifiedCount++;
                        }
                        else
                        {
                            report.SkippedCount++;
                        }
                    }
                }

                if (mislinkedRepairs.Count > 0 && _gameService != null)
                {
                    RepairMislinkedFiles(platform, mislinkedRepairs, report);
                }
            }

            lock (_reportLock)
            {
                _lastReport = report;
            }

            _logger.ProgressInfo(
                "Library integrity check complete: {0} verified, {1} skipped, {2} corrupted, {3} missing, {4} repaired (of {5} files).",
                report.VerifiedCount,
                report.SkippedCount,
                report.CorruptedCount,
                report.MissingCount,
                report.RepairedCount,
                report.TotalFiles);

            return report;
        }

        private void RepairMislinkedFiles(
            Platform platform,
            List<(RomFile RomFile, List<Game> LinkedGames, Game TargetGame, DatEntry DatEntry)> mislinkedRepairs,
            LibraryIntegrityReport report)
        {
            var updatedGames = new HashSet<Game>(ReferenceEqualityComparer.Instance);

            // Phase B1: Detach all mislinked RomFileIds first so swap chains (A <-> B) unblock cleanly.
            foreach (var repair in mislinkedRepairs)
            {
                foreach (var linked in repair.LinkedGames)
                {
                    linked.RomFileId = 0;
                    updatedGames.Add(linked);
                }
            }

            // Phase B2: Re-link each RomFile to its true Game or detach orphaned duplicates.
            var filesToRename = new List<RomFile>();
            foreach (var (romFile, linkedGames, targetGame, datEntry) in mislinkedRepairs)
            {
                var fullPath = Path.Combine(platform.Path, romFile.RelativePath);
                var oldTitle = string.Join(", ", linkedGames.Select(g => g.Title).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct());

                if (targetGame != null && targetGame.RomFileId == 0)
                {
                    targetGame.RomFileId = romFile.Id;
                    updatedGames.Add(targetGame);
                    filesToRename.Add(romFile);
                    report.RepairedCount++;

                    var message = $"Repaired mislinked ROM: re-linked '{romFile.RelativePath}' from '{oldTitle}' to '{targetGame.Title}' via verified DAT hash ({datEntry.GameName ?? datEntry.RomName}).";
                    report.Issues.Add(new LibraryIntegrityIssue
                    {
                        PlatformId = platform.Id,
                        PlatformTitle = platform.Title,
                        RomFileId = romFile.Id,
                        FullPath = fullPath,
                        IssueType = LibraryIntegrityIssueType.MislinkedRepaired,
                        Message = message
                    });
                    _logger.Info(message);
                }
                else
                {
                    _mediaFileService.Delete(romFile, DeleteMediaFileReason.ManualOverride);
                    report.RepairedCount++;

                    var message = $"Detached mislinked ROM '{romFile.RelativePath}' from '{oldTitle}' (hash matches '{datEntry.GameName ?? datEntry.RomName}', which already has a file or is outside this platform's catalog).";
                    report.Issues.Add(new LibraryIntegrityIssue
                    {
                        PlatformId = platform.Id,
                        PlatformTitle = platform.Title,
                        RomFileId = romFile.Id,
                        FullPath = fullPath,
                        IssueType = LibraryIntegrityIssueType.MislinkedRepaired,
                        Message = message
                    });
                    _logger.Info(message);
                }
            }

            // Phase B3: Persist all Game updates in one batch.
            if (updatedGames.Count > 0)
            {
                _gameService.UpdateMany(updatedGames.ToList());
            }

            // Phase B4: Rename/move re-linked files back to their authentic destination paths.
            if (_romFileMovingService != null)
            {
                foreach (var romFile in filesToRename)
                {
                    try
                    {
                        romFile.Path = null;
                        var moved = _romFileMovingService.MoveEpisodeFile(romFile, platform);
                        if (moved != null)
                        {
                            _mediaFileService.Update(moved);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Re-linked ROM file {0} for {1}, but failed to rename/move it to its target path", romFile.RelativePath, platform.Title);
                    }
                }
            }
        }

        private static HashSet<string> BuildDatTitleSet(DatEntry datEntry)
        {
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddCandidate(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return;
                }

                var clean = NormalizeTitleKey(raw);
                if (!string.IsNullOrWhiteSpace(clean))
                {
                    titles.Add(clean);
                }

                var parsed = RomParser.ParseRomName(raw)?.GameTitle;
                if (!string.IsNullOrWhiteSpace(parsed))
                {
                    var cleanParsed = NormalizeTitleKey(parsed);
                    if (!string.IsNullOrWhiteSpace(cleanParsed))
                    {
                        titles.Add(cleanParsed);
                    }

                    var normalizedArticle = NormalizeTitleKey(RomParser.NormalizeTitleArticle(parsed));
                    if (!string.IsNullOrWhiteSpace(normalizedArticle))
                    {
                        titles.Add(normalizedArticle);
                    }
                }
            }

            AddCandidate(datEntry?.GameName);
            if (!string.IsNullOrWhiteSpace(datEntry?.RomName))
            {
                AddCandidate(MediaFileExtensions.GetRomFileNameWithoutExtension(datEntry.RomName));
            }

            return titles;
        }

        private static bool DoesGameMatchDatTitles(Game game, HashSet<string> datTitles)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Title) || datTitles == null || datTitles.Count == 0)
            {
                return false;
            }

            var gameKey = NormalizeTitleKey(game.Title);
            if (!string.IsNullOrWhiteSpace(gameKey) && datTitles.Contains(gameKey))
            {
                return true;
            }

            var normalizedArticle = NormalizeTitleKey(RomParser.NormalizeTitleArticle(game.Title));
            return !string.IsNullOrWhiteSpace(normalizedArticle) && datTitles.Contains(normalizedArticle);
        }

        private static Game ResolveTargetGameForDatEntry(List<Game> platformGames, DatEntry datEntry, HashSet<string> datTitles)
        {
            var matches = platformGames.Where(g => DoesGameMatchDatTitles(g, datTitles)).ToList();
            if (matches.Count == 0)
            {
                return null;
            }

            if (matches.Count == 1)
            {
                return matches[0];
            }

            var rawLabel = !string.IsNullOrWhiteSpace(datEntry?.RomName) ? datEntry.RomName : datEntry?.GameName;
            var parsed = !string.IsNullOrWhiteSpace(rawLabel) ? RomParser.ParseRomName(rawLabel) : null;
            var expectedRegion = !string.IsNullOrWhiteSpace(rawLabel) || !string.IsNullOrWhiteSpace(datEntry?.Region)
                ? RegionHelper.GetRegionNumber(rawLabel ?? datEntry?.Region)
                : (int?)null;

            return matches
                .OrderByDescending(g => g.RomFileId == 0 ? 1 : 0)
                .ThenByDescending(g => expectedRegion.HasValue && g.RegionNumber == expectedRegion.Value ? 1 : 0)
                .ThenByDescending(g => !string.IsNullOrWhiteSpace(parsed?.Revision) && !string.IsNullOrWhiteSpace(g.FinaleType) && g.FinaleType.Contains(parsed.Revision, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenBy(g => g.Id)
                .First();
        }

        private static string NormalizeTitleKey(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var chars = new char[title.Length];
            var len = 0;
            foreach (var c in title)
            {
                if (char.IsLetterOrDigit(c))
                {
                    chars[len++] = char.ToLowerInvariant(c);
                }
            }

            return new string(chars, 0, len);
        }

        private bool? VerifyChdContainer(string fullPath, out string error)
        {
            return VerifyContainerWithTool("chdman", $"verify -i \"{fullPath}\"", "CHD", fullPath, out error);
        }

        private bool? VerifyRvzContainer(string fullPath, out string error)
        {
            return VerifyContainerWithTool("dolphin-tool", $"verify -i \"{fullPath}\"", "RVZ", fullPath, out error);
        }

        private bool? VerifyContainerWithTool(string executable, string arguments, string containerLabel, string fullPath, out string error)
        {
            error = null;
            if (_processProvider == null)
            {
                return null;
            }

            try
            {
                var result = _processProvider.StartAndCapture(executable, arguments);
                if (result == null)
                {
                    return null;
                }

                if (result.ExitCode == 0)
                {
                    return true;
                }

                var output = string.Join(" ", result.Lines.Select(l => l.Content)).Trim();
                error = string.IsNullOrWhiteSpace(output)
                    ? $"{executable} verify exited with code {result.ExitCode}"
                    : output;
                return false;
            }
            catch (Exception ex) when (ex is Win32Exception || ex is FileNotFoundException)
            {
                _logger.Debug(ex, "{0} not available; skipping {1} verification for '{2}'", executable, containerLabel, fullPath);
                return null;
            }
        }

        private static bool VerifyFileHashMatches(string fullPath, string expectedHash, out string actualHash)
        {
            actualHash = null;
            var expected = expectedHash.Trim();

            try
            {
                var ext = Path.GetExtension(fullPath);
                if (DiscSheetHelper.IsDiscSheetExtension(ext))
                {
                    var tracks = DiscSheetHelper.ResolveTrackFilesPrioritizingData(fullPath);
                    foreach (var trackPath in tracks)
                    {
                        if (string.IsNullOrWhiteSpace(trackPath) || !File.Exists(trackPath))
                        {
                            continue;
                        }

                        using var trackStream = File.OpenRead(trackPath);
                        var trackHash = ComputeHashForLength(trackStream, expected.Length);
                        actualHash ??= trackHash;
                        if (string.Equals(trackHash, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            actualHash = trackHash;
                            return true;
                        }
                    }

                    return false;
                }

                using (var rawStream = File.OpenRead(fullPath))
                {
                    actualHash = ComputeHashForLength(rawStream, expected.Length);
                    if (string.Equals(actualHash, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase))
                {
                    using var archive = ZipFile.OpenRead(fullPath);
                    var singleEntry = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).Take(2).ToList();
                    if (singleEntry.Count == 1)
                    {
                        using var entryStream = singleEntry[0].Open();
                        var entryHash = ComputeHashForLength(entryStream, expected.Length);
                        if (string.Equals(entryHash, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            actualHash = entryHash;
                            return true;
                        }
                    }
                }

                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string ComputeHashForLength(Stream stream, int expectedLength)
        {
            var computed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            RomStreamHasher.ComputeStreamHashes(
                stream,
                computed,
                computeCrc32: expectedLength == 8,
                computeSha256: expectedLength == 64);

            return expectedLength switch
            {
                40 => computed.TryGetValue("SHA-1", out var sha1) ? sha1 : null,
                32 => computed.TryGetValue("MD5", out var md5) ? md5 : null,
                64 => computed.TryGetValue("SHA-256", out var sha256) ? sha256 : null,
                8 => computed.TryGetValue("CRC32", out var crc32) ? crc32 : null,
                _ => computed.TryGetValue("SHA-1", out var fallbackSha1) ? fallbackSha1 : null
            };
        }
    }
}
