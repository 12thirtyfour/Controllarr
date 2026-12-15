using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Common.Processes;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles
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
        private readonly Logger _logger;
        private readonly object _reportLock = new object();
        private LibraryIntegrityReport _lastReport;

        public LibraryIntegrityService(
            IPlatformService platformService,
            IMediaFileService mediaFileService,
            IDiskProvider diskProvider,
            IProcessProvider processProvider,
            Logger logger,
            IGameService gameService = null,
            IDatCacheService datCacheService = null,
            IMoveRomFiles romFileMovingService = null,
            IFileHashCacheService fileHashCacheService = null)
        {
            _platformService = platformService;
            _mediaFileService = mediaFileService;
            _diskProvider = diskProvider;
            _processProvider = processProvider;
            _logger = logger;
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
                        if (TryGetOrComputeRomHashes(fullPath, out var crc32, out var md5, out var sha1, out var sha256, out var chdSha1))
                        {
                            var datEntry = !string.IsNullOrWhiteSpace(chdSha1)
                                ? _datCacheService.FindByChdSha1(chdSha1, platform.TitleSlug, platform.Title)
                                : _datCacheService.FindBestMatch(crc32, md5, sha1, sha256, platform.TitleSlug, platform.Title);

                            var verifiedHash = !string.IsNullOrWhiteSpace(sha1) ? sha1 : (!string.IsNullOrWhiteSpace(chdSha1) ? chdSha1 : crc32);
                            if (string.IsNullOrWhiteSpace(romFile.ReleaseHash) && !string.IsNullOrWhiteSpace(verifiedHash))
                            {
                                romFile.ReleaseHash = verifiedHash;
                                _mediaFileService.Update(romFile);
                            }

                            if (datEntry != null)
                            {
                                datMatched = true;
                                var linkedGames = gamesByFileId[romFile.Id].ToList();
                                var datTitles = BuildDatTitleSet(datEntry);
                                if (linkedGames.Count > 0 && datTitles.Count > 0 && !linkedGames.Any(g => DoesGameMatchDatTitles(g, datTitles)))
                                {
                                    var targetGame = ResolveTargetGameForDatEntry(platformGames, datEntry, datTitles);
                                    mislinkedRepairs.Add((romFile, linkedGames, targetGame, datEntry));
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

        private bool TryGetOrComputeRomHashes(
            string fullPath,
            out string crc32,
            out string md5,
            out string sha1,
            out string sha256,
            out string chdSha1)
        {
            crc32 = null;
            md5 = null;
            sha1 = null;
            sha256 = null;
            chdSha1 = null;

            try
            {
                var info = new FileInfo(fullPath);
                if (!info.Exists)
                {
                    return false;
                }

                if (_fileHashCacheService != null &&
                    _fileHashCacheService.TryGet(fullPath, info.Length, info.LastWriteTimeUtc.Ticks, false, out var cached) &&
                    cached != null)
                {
                    cached.TryGetValue("CRC32", out crc32);
                    cached.TryGetValue("MD5", out md5);
                    if (!cached.TryGetValue("SHA1", out sha1))
                    {
                        cached.TryGetValue("SHA-1", out sha1);
                    }

                    if (!cached.TryGetValue("SHA256", out sha256))
                    {
                        cached.TryGetValue("SHA-256", out sha256);
                    }

                    if (!cached.TryGetValue("CHDSHA1", out chdSha1))
                    {
                        cached.TryGetValue("CHD-SHA1", out chdSha1);
                    }

                    if (!string.IsNullOrWhiteSpace(crc32) ||
                        !string.IsNullOrWhiteSpace(sha1) ||
                        !string.IsNullOrWhiteSpace(md5) ||
                        !string.IsNullOrWhiteSpace(sha256) ||
                        !string.IsNullOrWhiteSpace(chdSha1))
                    {
                        return true;
                    }
                }

                var ext = Path.GetExtension(fullPath);
                if (string.Equals(ext, ".chd", StringComparison.OrdinalIgnoreCase))
                {
                    if (ChdHeaderReader.TryReadV5Sha1Hashes(fullPath, out _, out var dataSha1) &&
                        !string.IsNullOrWhiteSpace(dataSha1))
                    {
                        chdSha1 = dataSha1;
                        _fileHashCacheService?.Set(
                            fullPath,
                            info.Length,
                            info.LastWriteTimeUtc.Ticks,
                            false,
                            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["CHDSHA1"] = chdSha1 });
                        return true;
                    }

                    return false;
                }

                var computed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase))
                {
                    using var stream = File.OpenRead(fullPath);
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
                    var romEntries = archive.Entries
                        .Where(e => !string.IsNullOrEmpty(e.Name) && !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name))
                        .ToList();

                    if (romEntries.Count != 1)
                    {
                        return false;
                    }

                    using var entryStream = romEntries[0].Open();
                    RomStreamHasher.ComputeStreamHashes(entryStream, computed);
                }
                else
                {
                    // Skip very large loose disc images if not already cached to keep integrity checks responsive.
                    if (info.Length > 512L * 1024 * 1024)
                    {
                        return false;
                    }

                    using var stream = File.OpenRead(fullPath);
                    RomStreamHasher.ComputeStreamHashes(stream, computed);
                }

                computed.TryGetValue("CRC32", out crc32);
                computed.TryGetValue("MD5", out md5);
                computed.TryGetValue("SHA-1", out sha1);
                computed.TryGetValue("SHA-256", out sha256);

                if (_fileHashCacheService != null && computed.Count > 0)
                {
                    var cacheDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (!string.IsNullOrWhiteSpace(crc32))
                    {
                        cacheDict["CRC32"] = crc32;
                    }

                    if (!string.IsNullOrWhiteSpace(md5))
                    {
                        cacheDict["MD5"] = md5;
                    }

                    if (!string.IsNullOrWhiteSpace(sha1))
                    {
                        cacheDict["SHA1"] = sha1;
                    }

                    if (!string.IsNullOrWhiteSpace(sha256))
                    {
                        cacheDict["SHA256"] = sha256;
                    }

                    _fileHashCacheService.Set(fullPath, info.Length, info.LastWriteTimeUtc.Ticks, false, cacheDict);
                }

                return !string.IsNullOrWhiteSpace(crc32) ||
                       !string.IsNullOrWhiteSpace(sha1) ||
                       !string.IsNullOrWhiteSpace(md5) ||
                       !string.IsNullOrWhiteSpace(sha256);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to compute ROM hashes for '{0}' during integrity check", fullPath);
                return false;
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
            error = null;
            if (_processProvider == null)
            {
                return null;
            }

            try
            {
                var result = _processProvider.StartAndCapture("chdman", $"verify -i \"{fullPath}\"");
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
                    ? $"chdman verify exited with code {result.ExitCode}"
                    : output;
                return false;
            }
            catch (Exception ex) when (ex is Win32Exception || ex is FileNotFoundException)
            {
                _logger.Debug(ex, "chdman not available; skipping CHD verification for '{0}'", fullPath);
                return null;
            }
        }

        private static bool VerifyFileHashMatches(string fullPath, string expectedHash, out string actualHash)
        {
            actualHash = null;
            var expected = expectedHash.Trim();

            try
            {
                using (var rawStream = File.OpenRead(fullPath))
                {
                    actualHash = ComputeHashForLength(rawStream, expected.Length);
                    if (string.Equals(actualHash, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                if (string.Equals(Path.GetExtension(fullPath), ".zip", StringComparison.OrdinalIgnoreCase))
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
            switch (expectedLength)
            {
                case 40:
                    using (var sha1 = SHA1.Create())
                    {
                        return Convert.ToHexString(sha1.ComputeHash(stream)).ToLowerInvariant();
                    }

                case 32:
                    using (var md5 = MD5.Create())
                    {
                        return Convert.ToHexString(md5.ComputeHash(stream)).ToLowerInvariant();
                    }

                case 64:
                    using (var sha256 = SHA256.Create())
                    {
                        return Convert.ToHexString(sha256.ComputeHash(stream)).ToLowerInvariant();
                    }

                case 8:
                    return ComputeCrc32Hex(stream);

                default:
                    using (var sha1 = SHA1.Create())
                    {
                        return Convert.ToHexString(sha1.ComputeHash(stream)).ToLowerInvariant();
                    }
            }
        }

        private static string ComputeCrc32Hex(Stream stream)
        {
            const uint polynomial = 0xEDB88320u;
            var crc = 0xFFFFFFFFu;
            var buffer = new byte[81920];
            int bytesRead;

            while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (var i = 0; i < bytesRead; i++)
                {
                    crc ^= buffer[i];
                    for (var bit = 0; bit < 8; bit++)
                    {
                        crc = (crc & 1) != 0 ? (crc >> 1) ^ polynomial : crc >> 1;
                    }
                }
            }

            return (~crc).ToString("x8");
        }
    }
}
