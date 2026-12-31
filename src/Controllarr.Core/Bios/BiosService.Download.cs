using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Controllarr.Common.Http;
using Controllarr.Core.Download;
using Controllarr.Core.Download.Clients.InternetArchive;
using Controllarr.Core.Download.Clients.Mega;
using Controllarr.Core.History;
using Controllarr.Core.Indexers;
using Controllarr.Core.Indexers.InternetArchive;
using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Bios
{
    public partial class BiosService
    {
        private bool TryDownloadAndVerifyBios(BiosFile entry, string targetDir, string platformSlug = null)
        {
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                return false;
            }

            var destinationPath = Path.Combine(targetDir, entry.FileName);
            var stopwatch = Stopwatch.StartNew();

            try
            {
                Directory.CreateDirectory(targetDir);

                if (File.Exists(destinationPath))
                {
                    if (VerifyBios(destinationPath, entry.ExpectedMd5, entry.ExpectedSha1))
                    {
                        entry.FullPath = destinationPath;
                        entry.ResolvedPath = FormatDisplayPath(destinationPath);
                        entry.IsVerified = true;
                        entry.Status = 1;
                        return true;
                    }

                    _logger.Warn("Discarding invalid BIOS file at {0} before acquiring replacement", destinationPath);
                    try
                    {
                        File.Delete(destinationPath);
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex, "Failed to delete invalid BIOS file at {0}", destinationPath);
                    }
                }

                if (_httpClient == null)
                {
                    return false;
                }

                var candidateUrls = BuildCandidateDownloadUrls(entry);
                if (candidateUrls.Count == 0 &&
                    !string.IsNullOrWhiteSpace(entry.GamePlatform) &&
                    DarthsternieFirmwareArchive.SourceUrlsByPlatform.ContainsKey(entry.GamePlatform))
                {
                    SyncFirmwareUpdates(new[] { entry.GamePlatform });
                    candidateUrls = BuildCandidateDownloadUrls(entry);
                }

                var s3AuthHeader = GetInternetArchiveAuthHeader();
                var downloaded = false;
                var usedUrl = candidateUrls.FirstOrDefault() ?? string.Empty;

                InternetArchive.TrackTransferState(
                    destinationPath,
                    $"[BIOS] {entry.FileName} ({entry.PlatformTitle})",
                    destinationPath,
                    524288L,
                    0L,
                    0d,
                    DownloadItemStatus.Downloading);

                var triedUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool TryDownloadFromUrls(IEnumerable<string> urlsToTry)
                {
                    foreach (var url in urlsToTry)
                    {
                        if (string.IsNullOrWhiteSpace(url) || !triedUrls.Add(url))
                        {
                            continue;
                        }

                        var tempFile = Path.Combine(Path.GetTempPath(), $"bios_dl_{Guid.NewGuid():N}.tmp");
                        try
                        {
                            if (Mega.IsMegaUrl(url))
                            {
                                var (megaEmail, megaPassword) = GetMegaCredentials();
                                var megaTempDir = Path.Combine(Path.GetTempPath(), $"bios_mega_{Guid.NewGuid():N}");
                                try
                                {
                                    using var megaTimeoutCts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
                                    var megaOut = Mega.DownloadFromMegaAsync(
                                        url,
                                        megaTempDir,
                                        entry.FileName,
                                        megaEmail,
                                        megaPassword,
                                        (downloadedBytes, totalBytes, speed) =>
                                        {
                                            InternetArchive.TrackTransferState(
                                                destinationPath,
                                                $"[BIOS] {entry.FileName} ({entry.PlatformTitle})",
                                                destinationPath,
                                                Math.Max(524288L, totalBytes),
                                                downloadedBytes,
                                                speed,
                                                DownloadItemStatus.Downloading);
                                        },
                                        _logger,
                                        megaTimeoutCts.Token).GetAwaiter().GetResult();

                                    if (!string.IsNullOrWhiteSpace(megaOut) && File.Exists(megaOut))
                                    {
                                        File.Move(megaOut, tempFile, true);
                                    }
                                }
                                finally
                                {
                                    if (Directory.Exists(megaTempDir))
                                    {
                                        try
                                        {
                                            Directory.Delete(megaTempDir, true);
                                        }
                                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                                        {
                                            _logger?.Trace(ex, "Unable to clean up temporary MEGA BIOS directory {0}", megaTempDir);
                                        }
                                    }
                                }
                            }
                            else
                            {
                                var request = new HttpRequest(url)
                                {
                                    SuppressHttpError = true,
                                    AllowAutoRedirect = true,
                                    RequestTimeout = TimeSpan.FromSeconds(180)
                                };

                                if (!string.IsNullOrWhiteSpace(s3AuthHeader) &&
                                    url.Contains("archive.org", StringComparison.OrdinalIgnoreCase))
                                {
                                    request.Headers["Authorization"] = s3AuthHeader;
                                }

                                var response = _httpClient.Get(request);
                                if (response != null && !response.HasHttpError && response.ResponseData != null && response.ResponseData.Length > 0)
                                {
                                    File.WriteAllBytes(tempFile, response.ResponseData);
                                }
                            }

                            if (File.Exists(tempFile) && new FileInfo(tempFile).Length > 0)
                            {
                                var valid = false;
                                var targetIsArchive = entry.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                                if (targetIsArchive)
                                {
                                    File.Copy(tempFile, destinationPath, true);
                                    valid = VerifyBios(destinationPath, entry.ExpectedMd5, entry.ExpectedSha1);
                                    if (!valid && IsCompressedArchive(tempFile))
                                    {
                                        valid = TryExtractBiosFromArchive(tempFile, destinationPath, entry);
                                    }
                                }
                                else if (IsCompressedArchive(tempFile) || url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || url.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) || url.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                                {
                                    valid = TryExtractBiosFromArchive(tempFile, destinationPath, entry);
                                }
                                else
                                {
                                    File.Copy(tempFile, destinationPath, true);
                                    valid = VerifyBios(destinationPath, entry.ExpectedMd5, entry.ExpectedSha1);
                                }

                                if (valid)
                                {
                                    usedUrl = url;
                                    return true;
                                }

                                _logger.Warn("Downloaded BIOS file {0} from {1} does not match expected hashes. Discarding invalid payload.", entry.FileName, url);
                                if (File.Exists(destinationPath))
                                {
                                    try
                                    {
                                        File.Delete(destinationPath);
                                    }
                                    catch (Exception ex)
                                    {
                                        _logger.Error(ex, "Failed to delete invalid downloaded BIOS file at {0}", destinationPath);
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.Warn(ex, "Mirror fetch failed for BIOS {0} from {1}", entry.FileName, url);
                            if (File.Exists(destinationPath))
                            {
                                try
                                {
                                    File.Delete(destinationPath);
                                }
                                catch (Exception cleanupEx) when (cleanupEx is IOException || cleanupEx is UnauthorizedAccessException || cleanupEx is ArgumentException || cleanupEx is NotSupportedException)
                                {
                                    _logger?.Trace(cleanupEx, "Unable to remove invalid BIOS file {0}", destinationPath);
                                }
                            }
                        }
                        finally
                        {
                            if (File.Exists(tempFile))
                            {
                                try
                                {
                                    File.Delete(tempFile);
                                }
                                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                                {
                                    _logger?.Trace(ex, "Unable to remove temporary BIOS archive {0}", tempFile);
                                }
                            }
                        }
                    }

                    return false;
                }

                downloaded = TryDownloadFromUrls(candidateUrls);
                if (!downloaded)
                {
                    var dynamicUrls = DiscoverArchiveOrgCandidateUrls(entry, s3AuthHeader);
                    if (dynamicUrls.Count > 0)
                    {
                        downloaded = TryDownloadFromUrls(dynamicUrls);
                    }
                }

                if (!downloaded)
                {
                    var fallbackQueries = new List<string>();
                    if (!string.IsNullOrWhiteSpace(entry.ExpectedMd5))
                    {
                        fallbackQueries.Add($"\"{entry.ExpectedMd5}\"");
                    }

                    var baseName = Path.GetFileNameWithoutExtension(entry.FileName);
                    if (!string.IsNullOrWhiteSpace(baseName) &&
                        !string.Equals(baseName, entry.FileName, StringComparison.OrdinalIgnoreCase))
                    {
                        fallbackQueries.Add($"\"{baseName}\"");
                    }

                    foreach (var query in fallbackQueries)
                    {
                        if (downloaded)
                        {
                            break;
                        }

                        var secondaryUrls = DiscoverArchiveOrgCandidateUrls(entry, s3AuthHeader, query);
                        if (secondaryUrls.Count > 0)
                        {
                            downloaded = TryDownloadFromUrls(secondaryUrls);
                        }
                    }
                }

                if (downloaded && File.Exists(destinationPath))
                {
                    stopwatch.Stop();
                    var fileLength = new FileInfo(destinationPath).Length;
                    var elapsedSec = Math.Max(0.05d, stopwatch.Elapsed.TotalSeconds);
                    var speed = fileLength / elapsedSec;

                    InternetArchive.TrackTransferState(
                        destinationPath,
                        $"[BIOS] {entry.FileName} ({entry.PlatformTitle})",
                        destinationPath,
                        fileLength,
                        fileLength,
                        speed,
                        DownloadItemStatus.Completed);

                    entry.FullPath = destinationPath;
                    entry.ResolvedPath = FormatDisplayPath(destinationPath);
                    entry.IsVerified = true;
                    entry.Status = 1;

                    RecordBiosDownloadHistory(entry, platformSlug, destinationPath, usedUrl, fileLength);
                    InternetArchive.RemoveTrackedTransfer(destinationPath);
                    return true;
                }

                InternetArchive.RemoveTrackedTransfer(destinationPath);
                RecordBiosDownloadFailureHistory(entry, platformSlug, destinationPath, triedUrls.Count);
                if (File.Exists(destinationPath))
                {
                    try
                    {
                        File.Delete(destinationPath);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        _logger?.Trace(ex, "Unable to remove unverified BIOS file {0}", destinationPath);
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                InternetArchive.RemoveTrackedTransfer(destinationPath);
                RecordBiosDownloadFailureHistory(entry, platformSlug, destinationPath, 0);
                if (File.Exists(destinationPath))
                {
                    try
                    {
                        File.Delete(destinationPath);
                    }
                    catch (Exception cleanupEx) when (cleanupEx is IOException || cleanupEx is UnauthorizedAccessException || cleanupEx is ArgumentException || cleanupEx is NotSupportedException)
                    {
                        _logger?.Trace(cleanupEx, "Unable to remove failed BIOS download {0}", destinationPath);
                    }
                }

                _logger.Warn(ex, "Failed to download replacement BIOS file {0} for {1}", entry.FileName, entry.GamePlatform);
                return false;
            }
        }

        private (string Md5, string Sha1) ComputeBiosHashes(string filePath)
        {
            var info = new FileInfo(filePath);
            var length = info.Length;
            var lastWriteTicks = info.LastWriteTimeUtc.Ticks;

            if (_biosHashCache.TryGetValue(filePath, out var cached) &&
                cached.Length == length &&
                cached.LastWriteTicks == lastWriteTicks)
            {
                return (cached.Md5, cached.Sha1);
            }

            using var md5 = MD5.Create();
            using var sha1 = SHA1.Create();
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1024 * 1024, FileOptions.SequentialScan);

            var buffer = new byte[1024 * 1024];
            int bytesRead;
            while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                md5.TransformBlock(buffer, 0, bytesRead, buffer, 0);
                sha1.TransformBlock(buffer, 0, bytesRead, buffer, 0);
            }

            md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            sha1.TransformFinalBlock(Array.Empty<byte>(), 0, 0);

            var md5Hash = Convert.ToHexString(md5.Hash).ToLowerInvariant();
            var sha1Hash = Convert.ToHexString(sha1.Hash).ToLowerInvariant();

            if (_biosHashCache.Count >= 4096)
            {
                _biosHashCache.Clear();
            }

            _biosHashCache[filePath] = (length, lastWriteTicks, md5Hash, sha1Hash);
            return (md5Hash, sha1Hash);
        }

        private static bool IsCompressedArchive(string filePath)
        {
            if (!File.Exists(filePath))
            {
                return false;
            }

            var ext = Path.GetExtension(filePath)?.ToLowerInvariant() ?? string.Empty;
            if (ext is ".zip" or ".gz" or ".tgz" or ".tar" or ".7z" or ".rar")
            {
                return true;
            }

            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (fs.Length < 4)
                {
                    return false;
                }

                var header = new byte[6];
                var read = fs.Read(header, 0, header.Length);
                if (read >= 4)
                {
                    if (header[0] == 0x50 && header[1] == 0x4B &&
                        ((header[2] == 0x03 && header[3] == 0x04) || (header[2] == 0x05 && header[3] == 0x06)))
                    {
                        return true;
                    }

                    if (header[0] == 0x1F && header[1] == 0x8B)
                    {
                        return true;
                    }

                    if (read >= 6 && header[0] == 0x37 && header[1] == 0x7A && header[2] == 0xBC && header[3] == 0xAF && header[4] == 0x27 && header[5] == 0x1C)
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                StaticLogger.Trace(ex, "Archive magic-byte probe failed for {0}", filePath);
            }

            return false;
        }

        private bool TryExtractBiosFromArchive(string archivePath, string destinationPath, BiosFile entry)
        {
            var tempExtractDir = Path.Combine(Path.GetTempPath(), $"bios_extract_{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(tempExtractDir);
                var extracted = ExtractArchive(archivePath, tempExtractDir);
                if (!extracted)
                {
                    return false;
                }

                var files = Directory.GetFiles(tempExtractDir, "*.*", SearchOption.AllDirectories);
                if (files.Length == 0)
                {
                    return false;
                }

                foreach (var file in files)
                {
                    if (VerifyBios(file, entry.ExpectedMd5, entry.ExpectedSha1))
                    {
                        var destDir = Path.GetDirectoryName(destinationPath);
                        if (!string.IsNullOrWhiteSpace(destDir))
                        {
                            Directory.CreateDirectory(destDir);
                        }

                        File.Copy(file, destinationPath, true);
                        return true;
                    }
                }

                var nameMatch = files.FirstOrDefault(f =>
                    string.Equals(Path.GetFileName(f), entry.FileName, StringComparison.OrdinalIgnoreCase));

                if (nameMatch != null && VerifyBios(nameMatch, entry.ExpectedMd5, entry.ExpectedSha1))
                {
                    var destDir = Path.GetDirectoryName(destinationPath);
                    if (!string.IsNullOrWhiteSpace(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }

                    File.Copy(nameMatch, destinationPath, true);
                    return true;
                }

                if (files.Length == 1 && VerifyBios(files[0], entry.ExpectedMd5, entry.ExpectedSha1))
                {
                    var destDir = Path.GetDirectoryName(destinationPath);
                    if (!string.IsNullOrWhiteSpace(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }

                    File.Copy(files[0], destinationPath, true);
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed to extract BIOS archive from {0}", archivePath);
                return false;
            }
            finally
            {
                if (Directory.Exists(tempExtractDir))
                {
                    try
                    {
                        Directory.Delete(tempExtractDir, true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        _logger?.Trace(ex, "Unable to clean up temporary BIOS extraction directory {0}", tempExtractDir);
                    }
                }
            }
        }

        private static bool ExtractArchive(string archivePath, string destinationDirectory)
        {
            try
            {
                ZipFile.ExtractToDirectory(archivePath, destinationDirectory, true);
                return true;
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Zip extraction failed for BIOS archive {0}", archivePath);
            }

            try
            {
                using var fs = File.OpenRead(archivePath);
                var header = new byte[2];
                if (fs.Read(header, 0, 2) == 2 && header[0] == 0x1F && header[1] == 0x8B)
                {
                    fs.Position = 0;
                    using var gz = new GZipStream(fs, CompressionMode.Decompress);
                    var rawName = Path.GetFileNameWithoutExtension(archivePath);
                    if (rawName.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
                    {
                        rawName = Path.GetFileNameWithoutExtension(rawName);
                    }

                    var outPath = Path.Combine(destinationDirectory, rawName);
                    using var outFs = File.Create(outPath);
                    gz.CopyTo(outFs);
                    return true;
                }
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "GZip extraction failed for BIOS archive {0}", archivePath);
            }

            try
            {
                var tarStartInfo = new ProcessStartInfo
                {
                    FileName = "tar",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                tarStartInfo.ArgumentList.Add("-xf");
                tarStartInfo.ArgumentList.Add(archivePath);
                tarStartInfo.ArgumentList.Add("-C");
                tarStartInfo.ArgumentList.Add(destinationDirectory);

                using (var tarProcess = new Process { StartInfo = tarStartInfo })
                {
                    tarProcess.Start();
                    tarProcess.BeginOutputReadLine();
                    tarProcess.BeginErrorReadLine();
                    if (!tarProcess.WaitForExit(10000))
                    {
                        try
                        {
                            tarProcess.Kill(entireProcessTree: true);
                        }
                        catch (Exception)
                        {
                            // Best effort process termination
                        }

                        return false;
                    }

                    if (tarProcess.ExitCode == 0)
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Tar extraction failed for BIOS archive {0}", archivePath);
            }

            return false;
        }

        public bool VerifyBios(string filePath, string expectedMd5, string expectedSha1)
        {
            if (!File.Exists(filePath))
            {
                _logger.Warn($"BIOS file not found at path: {filePath}");
                return false;
            }

            try
            {
                var fileName = Path.GetFileName(filePath);
                if (IsCompressedArchive(filePath) && !IsArchiveBiosCatalogEntry(fileName))
                {
                    _logger.Warn($"BIOS file at {filePath} is a compressed archive, not a raw BIOS file.");
                    return false;
                }

                var (md5Hash, sha1Hash) = ComputeBiosHashes(filePath);
                var hasExpectedHash = !string.IsNullOrWhiteSpace(expectedMd5) || !string.IsNullOrWhiteSpace(expectedSha1);
                var md5Match = string.IsNullOrWhiteSpace(expectedMd5) ||
                               string.Equals(md5Hash, expectedMd5, StringComparison.InvariantCultureIgnoreCase);
                var sha1Match = string.IsNullOrWhiteSpace(expectedSha1) ||
                                string.Equals(sha1Hash, expectedSha1, StringComparison.InvariantCultureIgnoreCase);

                if ((hasExpectedHash && md5Match && sha1Match) ||
                    IsMatchingAlternateBiosHash(fileName, expectedMd5, expectedSha1, md5Hash, sha1Hash))
                {
                    _logger.Debug($"BIOS Verified successfully: {filePath}");
                    return true;
                }

                // Support 16-bit byte-swapped 128 KB Sega CD / Mega-CD BIOS dumps (e.g. bios_CD_J.bin from RetroPieBIOS)
                if (fileName.StartsWith("bios_CD_", StringComparison.OrdinalIgnoreCase))
                {
                    var fileInfo = new FileInfo(filePath);
                    if (fileInfo.Length == 131072)
                    {
                        using var md5 = MD5.Create();
                        using var sha1 = SHA1.Create();
                        var rawBytes = File.ReadAllBytes(filePath);
                        if (rawBytes.Length == 131072)
                        {
                            for (var i = 0; i < rawBytes.Length - 1; i += 2)
                            {
                                (rawBytes[i], rawBytes[i + 1]) = (rawBytes[i + 1], rawBytes[i]);
                            }

                            var swappedMd5 = BitConverter.ToString(md5.ComputeHash(rawBytes)).Replace("-", "").ToLowerInvariant();
                            var swappedSha1 = BitConverter.ToString(sha1.ComputeHash(rawBytes)).Replace("-", "").ToLowerInvariant();

                            var swappedMd5Match = string.IsNullOrWhiteSpace(expectedMd5) ||
                                                  string.Equals(swappedMd5, expectedMd5, StringComparison.InvariantCultureIgnoreCase);
                            var swappedSha1Match = string.IsNullOrWhiteSpace(expectedSha1) ||
                                                   string.Equals(swappedSha1, expectedSha1, StringComparison.InvariantCultureIgnoreCase);

                            if ((hasExpectedHash && swappedMd5Match && swappedSha1Match) ||
                                IsMatchingAlternateBiosHash(fileName, expectedMd5, expectedSha1, swappedMd5, swappedSha1))
                            {
                                _logger.Debug($"BIOS Verified successfully (16-bit byte-swapped): {filePath}");
                                return true;
                            }
                        }
                    }
                }

                if (IsCompressedArchive(filePath) && IsArchiveBiosCatalogEntry(fileName))
                    {
                        try
                        {
                            using var archive = ZipFile.OpenRead(filePath);
                            foreach (var entry in archive.Entries)
                            {
                                if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                                {
                                    continue;
                                }

                                using (var entryStream = entry.Open())
                                using (var memStream = new MemoryStream())
                                {
                                    entryStream.CopyTo(memStream);
                                    memStream.Position = 0;

                                    var entryBytes = memStream.ToArray();
                                    var entryMd5 = Convert.ToHexString(MD5.HashData(entryBytes)).ToLowerInvariant();
                                    var entrySha1 = Convert.ToHexString(SHA1.HashData(entryBytes)).ToLowerInvariant();

                                    var entryMd5Match = string.IsNullOrWhiteSpace(expectedMd5) ||
                                                        string.Equals(entryMd5, expectedMd5, StringComparison.InvariantCultureIgnoreCase);
                                    var entrySha1Match = string.IsNullOrWhiteSpace(expectedSha1) ||
                                                         string.Equals(entrySha1, expectedSha1, StringComparison.InvariantCultureIgnoreCase);

                                    if ((entryMd5Match && entrySha1Match) ||
                                        IsMatchingAlternateBiosHash(fileName, expectedMd5, expectedSha1, entryMd5, entrySha1) ||
                                        IsMatchingAlternateBiosHash(entry.Name, expectedMd5, expectedSha1, entryMd5, entrySha1))
                                    {
                                        _logger.Debug($"BIOS Verified inside archive {filePath}: entry {entry.FullName}");
                                        return true;
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger?.Trace(ex, "BIOS verification failed for {0}", filePath);
                        }
                    }

                _logger.Warn($"BIOS Verification failed. MD5: {md5Hash} (Expected: {expectedMd5}), SHA1: {sha1Hash} (Expected: {expectedSha1})");
                return false;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"Error verifying BIOS file: {filePath}");
                return false;
            }
        }

        private bool IsArchiveBiosCatalogEntry(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return GetEffectiveCatalogEntries().Any(b => string.Equals(b.FileName, fileName, StringComparison.OrdinalIgnoreCase));
        }

        private bool IsMatchingAlternateBiosHash(
            string fileName,
            string expectedMd5,
            string expectedSha1,
            string actualMd5,
            string actualSha1)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            if (AlternateBiosHashesByFileName.TryGetValue(fileName, out var alternates))
            {
                var catalogEntry = CanonicalBiosCatalog.FirstOrDefault(b =>
                    string.Equals(b.FileName, fileName, StringComparison.OrdinalIgnoreCase));
                var canonicalMatches = catalogEntry == null ||
                    ((string.IsNullOrWhiteSpace(expectedMd5) ||
                      string.Equals(expectedMd5, catalogEntry.ExpectedMd5, StringComparison.OrdinalIgnoreCase)) &&
                     (string.IsNullOrWhiteSpace(expectedSha1) ||
                      string.IsNullOrWhiteSpace(catalogEntry.ExpectedSha1) ||
                      string.Equals(expectedSha1, catalogEntry.ExpectedSha1, StringComparison.OrdinalIgnoreCase)));

                if (canonicalMatches)
                {
                    foreach (var alt in alternates)
                    {
                        var md5Match = !string.IsNullOrWhiteSpace(alt.Md5) &&
                                       string.Equals(actualMd5, alt.Md5, StringComparison.OrdinalIgnoreCase);
                        var sha1Match = string.IsNullOrWhiteSpace(alt.Sha1) ||
                                        string.Equals(actualSha1, alt.Sha1, StringComparison.OrdinalIgnoreCase);
                        if (md5Match && sha1Match)
                        {
                            return true;
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(actualMd5))
            {
                EnsureDarthsternieCacheLoaded();
                lock (_firmwareSyncLock)
                {
                    if (_syncedFirmwareEntries.Any(f =>
                        string.Equals(f.FileName, fileName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(f.ExpectedMd5, actualMd5, StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private string ResolveBiosGroupKey(string slugOrPlatform)
        {
            if (string.IsNullOrWhiteSpace(slugOrPlatform))
            {
                return string.Empty;
            }

            var trimmed = slugOrPlatform.Trim();

            if (_gameCatalogService != null && _gameCatalogService.TryGetPlatformEntryBySlug(trimmed, out var platformEntry))
            {
                trimmed = platformEntry.Slug;
            }

            if (CompanionBiosGroupBySlug.TryGetValue(trimmed, out var companionGroup))
            {
                return companionGroup;
            }

            return trimmed;
        }

        private List<string> BuildCandidateDownloadUrls(BiosFile entry)
        {
            var escapedFile = Uri.EscapeDataString(entry.FileName);
            var baseName = Path.GetFileNameWithoutExtension(entry.FileName);
            var escapedBase = Uri.EscapeDataString(baseName);

            var urls = new List<string>();

            if (!string.IsNullOrWhiteSpace(entry.DownloadUrl))
            {
                urls.Add(entry.DownloadUrl);
            }

            foreach (var dynamicUrl in GetDynamicFirmwareDownloadUrls(entry))
            {
                if (!urls.Contains(dynamicUrl, StringComparer.OrdinalIgnoreCase))
                {
                    urls.Add(dynamicUrl);
                }
            }

            var isZipFile = entry.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            var isFirmwareArchivePlatform =
                string.Equals(entry.GamePlatform, "switch", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.GamePlatform, "3ds", StringComparison.OrdinalIgnoreCase);

            if (!isFirmwareArchivePlatform)
            {
                if (AbdessSystemFolderByBiosGroup.TryGetValue(entry.GamePlatform, out var abdessFolder))
                {
                    if (abdessFolder.Contains(" - ", StringComparison.Ordinal))
                    {
                        var modernAbdessPath = string.Join("/", abdessFolder
                            .Split(new[] { " - " }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(segment => Uri.EscapeDataString(segment.Trim())));
                        urls.Add($"https://raw.githubusercontent.com/Abdess/retroarch_system/main/bios/{modernAbdessPath}/{escapedFile}");
                        if (!isZipFile)
                        {
                            urls.Add($"https://raw.githubusercontent.com/Abdess/retroarch_system/main/bios/{modernAbdessPath}/{escapedFile}.zip");
                        }
                    }

                    var escapedFolder = Uri.EscapeDataString(abdessFolder);
                    urls.Add($"https://raw.githubusercontent.com/Abdess/retroarch_system/main/bios/{escapedFolder}/{escapedFile}");
                    if (!isZipFile)
                    {
                        urls.Add($"https://raw.githubusercontent.com/Abdess/retroarch_system/main/bios/{escapedFolder}/{escapedFile}.zip");
                    }
                }

                if (string.Equals(entry.FileName, "sgb_bios.bin", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add("https://raw.githubusercontent.com/Abdess/retroarch_system/main/bios/Nintendo%20-%20Game%20Boy/sgb_bios.bin");
                }
                else if (string.Equals(entry.FileName, "IPL.bin", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add("https://raw.githubusercontent.com/Abdess/retroarch_system/main/bios/Nintendo%20-%20GameCube%20-%20Wii/GC/USA/IPL.bin");
                }
                else if (string.Equals(entry.FileName, "cdimono1.zip", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add("https://raw.githubusercontent.com/Abdess/retroarch_system/main/bios/Philips%20-%20CD-i/same_cdi/bios/cdimono1.zip");
                }

                urls.Add($"https://raw.githubusercontent.com/archtaurus/RetroPieBIOS/master/BIOS/{escapedFile}");

                if (string.Equals(entry.GamePlatform, "dreamcast", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add($"https://raw.githubusercontent.com/archtaurus/RetroPieBIOS/master/BIOS/dc/{escapedFile}");
                }
                else if (string.Equals(entry.GamePlatform, "ps2", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add($"https://raw.githubusercontent.com/archtaurus/RetroPieBIOS/master/BIOS/pcsx2/bios/{escapedFile}");
                }
                else if (string.Equals(entry.GamePlatform, "psp", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add($"https://raw.githubusercontent.com/archtaurus/RetroPieBIOS/master/BIOS/PPSSPP/{escapedFile}");
                }
                else if (string.Equals(entry.FileName, "coleco.rom", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add("https://raw.githubusercontent.com/archtaurus/RetroPieBIOS/master/BIOS/colecovision.rom");
                }

                if (AbdessSystemFolderByBiosGroup.TryGetValue(entry.GamePlatform, out var legacyAbdessFolder))
                {
                    var escapedFolder = Uri.EscapeDataString(legacyAbdessFolder);
                    urls.Add($"https://raw.githubusercontent.com/Abdess/retroarch_system/libretro/{escapedFolder}/{escapedFile}");
                    if (!isZipFile)
                    {
                        urls.Add($"https://raw.githubusercontent.com/Abdess/retroarch_system/libretro/{escapedFolder}/{escapedFile}.zip");
                    }
                }

                urls.Add($"https://archive.org/download/RetroarchSystemFiles/Retroarch-System/{escapedFile}");
                urls.Add($"https://archive.org/download/retroarch_bios/{escapedFile}");
                urls.Add($"https://archive.org/download/retroarch_bios/system/{escapedFile}");
                if (!isZipFile)
                {
                    urls.Add($"https://archive.org/download/RetroarchSystemFiles/Retroarch-System/{escapedFile}.zip");
                    urls.Add($"https://archive.org/download/RetroarchSystemFiles/Retroarch-System/{escapedBase}.zip");
                    urls.Add($"https://archive.org/download/retroarch_bios/{escapedFile}.zip");
                    urls.Add($"https://archive.org/download/retroarch_bios/{escapedBase}.zip");
                    urls.Add($"https://archive.org/download/retroarch_bios/system/{escapedFile}.zip");
                }

                urls.Add($"https://archive.org/download/github.com-BatoceraPLUS-Batocera.PLUS-UPDATE-bios_-_2023-08-09_14-37-07/bios/{escapedFile}");

                if (string.Equals(entry.GamePlatform, "dreamcast", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add($"https://archive.org/download/github.com-BatoceraPLUS-Batocera.PLUS-UPDATE-bios_-_2023-08-09_14-37-07/bios/dc/{escapedFile}");
                }
                else if (string.Equals(entry.GamePlatform, "ps2", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add($"https://archive.org/download/github.com-BatoceraPLUS-Batocera.PLUS-UPDATE-bios_-_2023-08-09_14-37-07/bios/ps2/{escapedFile}");
                }
                else if (string.Equals(entry.GamePlatform, "ps3", StringComparison.OrdinalIgnoreCase))
                {
                    urls.Add($"https://archive.org/download/PS3UPDAT-PUP/{escapedFile}");
                    urls.Add($"https://archive.org/download/PS3SOFTWARE/{escapedFile}");
                }
            }

            return urls.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private (string Email, string Password) GetMegaCredentials()
        {
            try
            {
                var megaDef = _downloadClientRepository?.All()?
                    .FirstOrDefault(d => d.Settings is MegaSettings);

                if (megaDef?.Settings is MegaSettings settings &&
                    !string.IsNullOrWhiteSpace(settings.Email) &&
                    !string.IsNullOrWhiteSpace(settings.Password))
                {
                    return (settings.Email.Trim(), settings.Password);
                }
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to read MEGA download client credentials");
            }

            return (null, null);
        }

        private string GetInternetArchiveAuthHeader()
        {
            try
            {
                var definitions = _indexerFactory?.All();
                if (definitions == null)
                {
                    return null;
                }

                foreach (var def in definitions)
                {
                    if (def.Settings is InternetArchiveIndexerSettings iaSettings &&
                        !string.IsNullOrWhiteSpace(iaSettings.S3AccessKey) &&
                        !string.IsNullOrWhiteSpace(iaSettings.S3SecretKey))
                    {
                        return $"LOW {iaSettings.S3AccessKey.Trim()}:{iaSettings.S3SecretKey.Trim()}";
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to read Internet Archive S3 credentials");
            }

            return null;
        }

        private List<string> DiscoverArchiveOrgCandidateUrls(BiosFile entry, string s3AuthHeader, string customQuery = null)
        {
            var exactHashMatches = new List<string>();
            var fallbackMatches = new List<string>();
            if (_httpClient == null || string.IsNullOrWhiteSpace(entry?.FileName))
            {
                return exactHashMatches;
            }

            try
            {
                var searchQuery = string.IsNullOrWhiteSpace(customQuery) ? $"\"{entry.FileName}\"" : customQuery;
                var searchUrl = $"https://archive.org/advancedsearch.php?q={Uri.EscapeDataString(searchQuery)}&fl[]=identifier&rows=15&output=json";
                var searchReq = new HttpRequest(searchUrl, HttpAccept.Json)
                {
                    SuppressHttpError = true,
                    RequestTimeout = TimeSpan.FromSeconds(12)
                };

                var searchResp = _httpClient.Get(searchReq);
                if (searchResp == null || searchResp.HasHttpError || string.IsNullOrWhiteSpace(searchResp.Content))
                {
                    return exactHashMatches;
                }

                var searchJson = Newtonsoft.Json.Linq.JObject.Parse(searchResp.Content);
                var docs = searchJson["response"]?["docs"] as Newtonsoft.Json.Linq.JArray;
                if (docs == null)
                {
                    return exactHashMatches;
                }

                var baseName = Path.GetFileNameWithoutExtension(entry.FileName);
                foreach (var doc in docs)
                {
                    var id = doc["identifier"]?.ToString();
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    try
                    {
                        var metaUrl = $"https://archive.org/metadata/{Uri.EscapeDataString(id)}/files";
                        var metaReq = new HttpRequest(metaUrl, HttpAccept.Json)
                        {
                            SuppressHttpError = true,
                            RequestTimeout = TimeSpan.FromSeconds(12)
                        };

                        if (!string.IsNullOrWhiteSpace(s3AuthHeader))
                        {
                            metaReq.Headers["Authorization"] = s3AuthHeader;
                        }

                        var metaResp = _httpClient.Get(metaReq);
                        if (metaResp == null || metaResp.HasHttpError || string.IsNullOrWhiteSpace(metaResp.Content))
                        {
                            continue;
                        }

                        var metaJson = Newtonsoft.Json.Linq.JObject.Parse(metaResp.Content);
                        var files = metaJson["result"] as Newtonsoft.Json.Linq.JArray;
                        if (files == null)
                        {
                            continue;
                        }

                        foreach (var file in files)
                        {
                            var fileName = file["name"]?.ToString();
                            if (string.IsNullOrWhiteSpace(fileName))
                            {
                                continue;
                            }

                            var leaf = Path.GetFileName(fileName);
                            var isExactFile = string.Equals(leaf, entry.FileName, StringComparison.OrdinalIgnoreCase);
                            var isSingleArchive =
                                string.Equals(leaf, $"{entry.FileName}.zip", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(leaf, $"{baseName}.zip", StringComparison.OrdinalIgnoreCase);
                            var isPackArchive = !isSingleArchive &&
                                (leaf.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || leaf.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)) &&
                                (leaf.Contains("bios", StringComparison.OrdinalIgnoreCase) ||
                                 (!string.IsNullOrWhiteSpace(entry.GamePlatform) && leaf.Contains(entry.GamePlatform, StringComparison.OrdinalIgnoreCase)));

                            if (!isExactFile && !isSingleArchive && !isPackArchive)
                            {
                                continue;
                            }

                            var metaMd5 = file["md5"]?.ToString();
                            var metaSha1 = file["sha1"]?.ToString();
                            if (isExactFile && (!string.IsNullOrWhiteSpace(metaMd5) || !string.IsNullOrWhiteSpace(metaSha1)))
                            {
                                var md5Ok = string.IsNullOrWhiteSpace(entry.ExpectedMd5) ||
                                            string.IsNullOrWhiteSpace(metaMd5) ||
                                            string.Equals(metaMd5, entry.ExpectedMd5, StringComparison.OrdinalIgnoreCase);
                                var sha1Ok = string.IsNullOrWhiteSpace(entry.ExpectedSha1) ||
                                             string.IsNullOrWhiteSpace(metaSha1) ||
                                             string.Equals(metaSha1, entry.ExpectedSha1, StringComparison.OrdinalIgnoreCase);

                                var exactMatch = md5Ok && sha1Ok;
                                var altMatch = IsMatchingAlternateBiosHash(entry.FileName, entry.ExpectedMd5, entry.ExpectedSha1, metaMd5, metaSha1);
                                if (!exactMatch && !altMatch)
                                {
                                    _logger.Debug("Skipping Archive.org candidate {0}/{1} due to metadata hash mismatch (md5={2}, sha1={3})", id, leaf, metaMd5, metaSha1);
                                    continue;
                                }

                                var escapedExact = string.Join("/", fileName.TrimStart('/').Split('/').Select(Uri.EscapeDataString));
                                exactHashMatches.Add($"https://archive.org/download/{Uri.EscapeDataString(id)}/{escapedExact}");
                                continue;
                            }

                            var escapedPath = string.Join("/", fileName.TrimStart('/').Split('/').Select(Uri.EscapeDataString));
                            fallbackMatches.Add($"https://archive.org/download/{Uri.EscapeDataString(id)}/{escapedPath}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Archive.org metadata inspection failed for {0}/{1}; continuing to next item", entry.FileName, id);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Dynamic Archive.org BIOS discovery failed for {0}", entry.FileName);
            }

            return exactHashMatches
                .Concat(fallbackMatches)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void RecordBiosDownloadHistory(
            BiosFile entry,
            string requestedPlatformSlug,
            string destinationPath,
            string sourceUrl,
            long fileSize)
        {
            try
            {
                if (_seriesService == null || _episodeRepository == null || _historyRepository == null)
                {
                    return;
                }

                var matchedSeries = FindMatchingSeries(entry.GamePlatform, requestedPlatformSlug);
                if (matchedSeries == null || matchedSeries.Id <= 0)
                {
                    return;
                }

                var biosEpisodeTitle = $"[BIOS] {entry.FileName}";
                var existingEpisodes = _episodeRepository.GetEpisodes(matchedSeries.Id) ?? new List<Game>();
                var biosEpisode = existingEpisodes.FirstOrDefault(e =>
                    string.Equals(e.Title, biosEpisodeTitle, StringComparison.OrdinalIgnoreCase));

                if (biosEpisode == null)
                {
                    var nextEpNum = existingEpisodes.Where(e => e.RegionNumber == 99).Select(e => e.GameNumber).DefaultIfEmpty(0).Max() + 1;
                    biosEpisode = new Game
                    {
                        PlatformId = matchedSeries.Id,
                        CatalogId = 9000000 + Math.Abs($"{entry.GamePlatform}:{entry.FileName}".GetHashCode() % 900000),
                        RegionNumber = 99,
                        GameNumber = nextEpNum,
                        AbsoluteGameNumber = nextEpNum,
                        Title = biosEpisodeTitle,
                        FinaleType = "Firmware / BIOS",
                        Overview = entry.Description ?? $"{entry.PlatformTitle} System BIOS ({entry.FileName})",
                        ReleaseDate = DateTime.UtcNow.ToString("yyyy-MM-dd"),
                        ReleaseDateUtc = DateTime.UtcNow,
                        Monitored = false,
                        Ratings = new Ratings { Votes = 100, Value = 10.0m }
                    };

                    _episodeRepository.Insert(biosEpisode);
                }

                var sourceTitle = $"{entry.FileName} ({entry.PlatformTitle} BIOS)";
                var qualityModel = new QualityModel(Quality.Unknown);
                var languages = new List<Language> { Language.English };
                var now = DateTime.UtcNow;

                var isMegaSource = Mega.IsMegaUrl(sourceUrl);
                var downloadClientKey = isMegaSource ? "Mega" : "InternetArchive";
                var downloadClientName = isMegaSource ? "Mega.nz (BIOS Auto-Downloader)" : "HTTPS (BIOS Auto-Downloader)";

                var grabbedHistory = new GameHistory
                {
                    EventType = GameHistoryEventType.Grabbed,
                    Date = now,
                    Quality = qualityModel,
                    SourceTitle = sourceTitle,
                    PlatformId = matchedSeries.Id,
                    GameId = biosEpisode.Id,
                    DownloadId = destinationPath,
                    Languages = languages
                };
                grabbedHistory.Data.Add("Indexer", "System BIOS Repository");
                grabbedHistory.Data.Add("DownloadClient", downloadClientKey);
                grabbedHistory.Data.Add("DownloadClientName", downloadClientName);
                grabbedHistory.Data.Add("Protocol", ((int)DownloadProtocol.Http).ToString());
                grabbedHistory.Data.Add("Size", fileSize.ToString());
                grabbedHistory.Data.Add("DownloadUrl", sourceUrl);
                _historyRepository.Insert(grabbedHistory);

                var importedHistory = new GameHistory
                {
                    EventType = GameHistoryEventType.DownloadFolderImported,
                    Date = now.AddMilliseconds(50),
                    Quality = qualityModel,
                    SourceTitle = sourceTitle,
                    PlatformId = matchedSeries.Id,
                    GameId = biosEpisode.Id,
                    DownloadId = destinationPath,
                    Languages = languages
                };
                importedHistory.Data.Add("DroppedPath", destinationPath);
                importedHistory.Data.Add("ImportedPath", destinationPath);
                importedHistory.Data.Add("DownloadClient", downloadClientKey);
                importedHistory.Data.Add("DownloadClientName", downloadClientName);
                importedHistory.Data.Add("Size", fileSize.ToString());
                _historyRepository.Insert(importedHistory);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to record history entry for BIOS download {0}", entry.FileName);
            }
        }

        private void RecordBiosDownloadFailureHistory(
            BiosFile entry,
            string requestedPlatformSlug,
            string destinationPath,
            int attemptedUrlCount)
        {
            try
            {
                if (_seriesService == null || _episodeRepository == null || _historyRepository == null)
                {
                    return;
                }

                var matchedSeries = FindMatchingSeries(entry.GamePlatform, requestedPlatformSlug);
                if (matchedSeries == null || matchedSeries.Id <= 0)
                {
                    return;
                }

                var biosEpisodeTitle = $"[BIOS] {entry.FileName}";
                var existingEpisodes = _episodeRepository.GetEpisodes(matchedSeries.Id) ?? new List<Game>();
                var biosEpisode = existingEpisodes.FirstOrDefault(e =>
                    string.Equals(e.Title, biosEpisodeTitle, StringComparison.OrdinalIgnoreCase));

                if (biosEpisode == null)
                {
                    var nextEpNum = existingEpisodes.Where(e => e.RegionNumber == 99).Select(e => e.GameNumber).DefaultIfEmpty(0).Max() + 1;
                    biosEpisode = new Game
                    {
                        PlatformId = matchedSeries.Id,
                        CatalogId = 9000000 + Math.Abs($"{entry.GamePlatform}:{entry.FileName}".GetHashCode() % 900000),
                        RegionNumber = 99,
                        GameNumber = nextEpNum,
                        AbsoluteGameNumber = nextEpNum,
                        Title = biosEpisodeTitle,
                        FinaleType = "Firmware / BIOS",
                        Overview = entry.Description ?? $"{entry.PlatformTitle} System BIOS ({entry.FileName})",
                        ReleaseDate = DateTime.UtcNow.ToString("yyyy-MM-dd"),
                        ReleaseDateUtc = DateTime.UtcNow,
                        Monitored = false,
                        Ratings = new Ratings { Votes = 100, Value = 10.0m }
                    };

                    _episodeRepository.Insert(biosEpisode);
                }

                var failedHistory = new GameHistory
                {
                    EventType = GameHistoryEventType.DownloadFailed,
                    Date = DateTime.UtcNow,
                    Quality = new QualityModel(Quality.Unknown),
                    SourceTitle = $"{entry.FileName} ({entry.PlatformTitle} BIOS)",
                    PlatformId = matchedSeries.Id,
                    GameId = biosEpisode.Id,
                    DownloadId = destinationPath,
                    Languages = new List<Language> { Language.English }
                };
                failedHistory.Data.Add("DownloadClient", "BiosAutoDownloader");
                failedHistory.Data.Add("DownloadClientName", "BIOS Auto-Downloader");
                failedHistory.Data.Add("Message", $"Exhausted {attemptedUrlCount} candidate source(s) without a verified BIOS match.");
                _historyRepository.Insert(failedHistory);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to record failure history entry for BIOS download {0}", entry.FileName);
            }
        }
    }
}
