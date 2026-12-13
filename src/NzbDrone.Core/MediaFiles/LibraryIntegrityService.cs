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
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles
{
    public enum LibraryIntegrityIssueType
    {
        Missing,
        HashMismatch,
        CorruptedContainer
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
        private readonly Logger _logger;
        private readonly object _reportLock = new object();
        private LibraryIntegrityReport _lastReport;

        public LibraryIntegrityService(
            IPlatformService platformService,
            IMediaFileService mediaFileService,
            IDiskProvider diskProvider,
            IProcessProvider processProvider,
            Logger logger)
        {
            _platformService = platformService;
            _mediaFileService = mediaFileService;
            _diskProvider = diskProvider;
            _processProvider = processProvider;
            _logger = logger;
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
                    if (string.Equals(ext, ".chd", StringComparison.OrdinalIgnoreCase))
                    {
                        var chdStatus = VerifyChdContainer(fullPath, out var chdError);
                        if (chdStatus == false)
                        {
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
                            report.VerifiedCount++;
                        }
                        else
                        {
                            report.SkippedCount++;
                        }

                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(romFile.ReleaseHash))
                    {
                        report.SkippedCount++;
                        continue;
                    }

                    if (VerifyFileHashMatches(fullPath, romFile.ReleaseHash, out var actualHash))
                    {
                        report.VerifiedCount++;
                    }
                    else
                    {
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
            }

            lock (_reportLock)
            {
                _lastReport = report;
            }

            _logger.ProgressInfo(
                "Library integrity check complete: {0} verified, {1} skipped, {2} corrupted, {3} missing (of {4} files).",
                report.VerifiedCount,
                report.SkippedCount,
                report.CorruptedCount,
                report.MissingCount,
                report.TotalFiles);

            return report;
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
