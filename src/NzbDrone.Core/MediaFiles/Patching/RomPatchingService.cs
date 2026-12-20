using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.Intake;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Platforms;
using SharpCompress.Archives;

namespace NzbDrone.Core.MediaFiles.Patching
{
    public partial class RomPatchingService : IRomPatchingService
    {
        private const long MaxIpsRomBytes = 32L * 1024 * 1024;
        private static readonly TimeSpan PatchedDownloadTtl = TimeSpan.FromMinutes(30);
        private static readonly Regex DownloadTokenRegex = new Regex("^[0-9a-fA-F]{32}$", RegexOptions.Compiled);
        private static readonly ConcurrentDictionary<string, PatchedDownloadRecord> PatchedDownloads = new ConcurrentDictionary<string, PatchedDownloadRecord>(StringComparer.OrdinalIgnoreCase);

        private sealed class PatchedDownloadRecord
        {
            public string FilePath { get; set; }
            public string DownloadFileName { get; set; }
            public DateTime CreatedUtc { get; set; }
        }

        private static readonly HashSet<string> SupportedPatchExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".ips",
            ".bps",
            ".xdelta",
            ".vcdiff"
        };

        private static readonly HashSet<string> NonPatchableCompressedDiscExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".chd",
            ".rvz",
            ".cso",
            ".wbfs",
            ".pbp",
            ".wua",
            ".wux",
            ".wud"
        };

        private static readonly HashSet<string> OpticalDiscExtensionsForIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".chd", ".rvz", ".cso", ".wbfs", ".pbp", ".wua", ".wux", ".wud",
            ".iso", ".cue", ".gdi", ".cdi", ".xiso", ".gcm", ".ciso",
            ".nsp", ".xci", ".nsz", ".pkg"
        };

        private static readonly uint[] Crc32Table = BuildCrc32Table();
        private static readonly VcdiffInstructionPair[] DefaultVcdiffCodeTable = BuildDefaultVcdiffCodeTable();

        private readonly IDiskProvider _diskProvider;
        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDatCacheService _datCacheService;
        private readonly IRomIntakePipeline _romIntakePipeline;
        private readonly Logger _logger;

        public RomPatchingService(
            IDiskProvider diskProvider = null,
            IPlatformService seriesService = null,
            IGameService episodeService = null,
            IMediaFileService mediaFileService = null,
            IDatCacheService datCacheService = null,
            IRomIntakePipeline romIntakePipeline = null,
            Logger logger = null)
        {
            _diskProvider = diskProvider;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _datCacheService = datCacheService;
            _romIntakePipeline = romIntakePipeline;
            _logger = logger;
        }

        public bool IsPatchFile(string filePathOrName)
        {
            if (string.IsNullOrWhiteSpace(filePathOrName))
            {
                return false;
            }

            var ext = Path.GetExtension(filePathOrName);
            return !string.IsNullOrWhiteSpace(ext) && SupportedPatchExtensions.Contains(ext);
        }

        public RomPatchFormat DetectFormat(byte[] patchBytes, string fileName = null)
        {
            if (patchBytes != null && patchBytes.Length >= 5 &&
                patchBytes[0] == (byte)'P' &&
                patchBytes[1] == (byte)'A' &&
                patchBytes[2] == (byte)'T' &&
                patchBytes[3] == (byte)'C' &&
                patchBytes[4] == (byte)'H')
            {
                return RomPatchFormat.Ips;
            }

            if (patchBytes != null && patchBytes.Length >= 4 &&
                patchBytes[0] == (byte)'B' &&
                patchBytes[1] == (byte)'P' &&
                patchBytes[2] == (byte)'S' &&
                patchBytes[3] == (byte)'1')
            {
                return RomPatchFormat.Bps;
            }

            if (patchBytes != null && patchBytes.Length >= 4 &&
                patchBytes[0] == 0xD6 &&
                patchBytes[1] == 0xC3 &&
                patchBytes[2] == 0xC4 &&
                patchBytes[3] == 0x00)
            {
                return RomPatchFormat.Xdelta;
            }

            if (!string.IsNullOrWhiteSpace(fileName))
            {
                var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
                return ext switch
                {
                    ".ips" => RomPatchFormat.Ips,
                    ".bps" => RomPatchFormat.Bps,
                    ".xdelta" => RomPatchFormat.Xdelta,
                    ".vcdiff" => RomPatchFormat.Xdelta,
                    _ => RomPatchFormat.Unknown
                };
            }

            return RomPatchFormat.Unknown;
        }

        public byte[] ApplyPatch(byte[] sourceBytes, byte[] patchBytes, RomPatchFormat format = RomPatchFormat.Unknown)
        {
            if (sourceBytes == null)
            {
                throw new ArgumentNullException(nameof(sourceBytes));
            }

            if (patchBytes == null || patchBytes.Length == 0)
            {
                throw new ArgumentNullException(nameof(patchBytes));
            }

            if (format == RomPatchFormat.Unknown)
            {
                format = DetectFormat(patchBytes);
            }

            return format switch
            {
                RomPatchFormat.Ips => ApplyIpsPatch(sourceBytes, patchBytes),
                RomPatchFormat.Bps => ApplyBpsPatch(sourceBytes, patchBytes),
                RomPatchFormat.Xdelta => ApplyVcdiffPatch(sourceBytes, patchBytes),
                _ => throw new InvalidDataException("Unsupported or unrecognized ROM patch format.")
            };
        }

        public uint? TryReadBpsSourceCrc32(byte[] patchBytes)
        {
            if (patchBytes == null || patchBytes.Length < 16 || DetectFormat(patchBytes) != RomPatchFormat.Bps)
            {
                return null;
            }

            return BitConverter.ToUInt32(patchBytes, patchBytes.Length - 12);
        }

        public uint? TryReadBpsTargetCrc32(byte[] patchBytes)
        {
            if (patchBytes == null || patchBytes.Length < 16 || DetectFormat(patchBytes) != RomPatchFormat.Bps)
            {
                return null;
            }

            return BitConverter.ToUInt32(patchBytes, patchBytes.Length - 8);
        }

        public RomPatchResultModel TryApplyPatchFileForSeries(string patchOrArchivePath, Platform series)
        {
            if (string.IsNullOrWhiteSpace(patchOrArchivePath) || series == null)
            {
                return new RomPatchResultModel
                {
                    Success = false,
                    Message = "Patch path and target platform are required."
                };
            }

            return ApplyPatchToLibrary(new RomPatchRequestModel
            {
                SeriesId = series.Id,
                PatchFilePath = patchOrArchivePath,
                RequireDatVerification = _romIntakePipeline != null || (_datCacheService?.GetAllDatFiles()?.Any() ?? false)
            });
        }

        public Stream TryOpenPatchedDownload(string token, out string fileName)
        {
            fileName = null;
            if (string.IsNullOrWhiteSpace(token) || !DownloadTokenRegex.IsMatch(token))
            {
                return null;
            }

            PurgeExpiredPatchedDownloads();

            if (!PatchedDownloads.TryGetValue(token, out var record) || string.IsNullOrWhiteSpace(record?.FilePath))
            {
                return null;
            }

            var managedDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(GetPatchedDownloadsDirectory())) + Path.DirectorySeparatorChar;
            var fullPath = Path.GetFullPath(record.FilePath);
            if (!fullPath.StartsWith(managedDir, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
            {
                PatchedDownloads.TryRemove(token, out _);
                return null;
            }

            fileName = record.DownloadFileName;
            return new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        public RomPatchInspectResultModel InspectPatch(RomPatchRequestModel request)
        {
            if (request == null)
            {
                return new RomPatchInspectResultModel
                {
                    Success = false,
                    Message = "Patch request cannot be null."
                };
            }

            try
            {
                var (patchBytes, effectivePatchName) = LoadPatchBytes(request);
                if (patchBytes == null || patchBytes.Length == 0)
                {
                    return new RomPatchInspectResultModel
                    {
                        Success = false,
                        Message = "Unable to read .ips, .bps, or .xdelta patch content."
                    };
                }

                var format = DetectFormat(patchBytes, effectivePatchName);
                if (format == RomPatchFormat.Unknown)
                {
                    return new RomPatchInspectResultModel
                    {
                        Success = false,
                        PatchFileName = effectivePatchName,
                        Message = "File is not a valid .ips, .bps, or .xdelta / VCDIFF patch."
                    };
                }

                Platform series = null;
                if (request.SeriesId.HasValue && request.SeriesId.Value > 0 && _seriesService != null)
                {
                    series = _seriesService.GetSeries(request.SeriesId.Value);
                }

                if (format == RomPatchFormat.Bps)
                {
                    var (sourceSize, targetSize, expectedSourceCrc32, expectedTargetCrc32) = TryReadBpsHeaderInfo(patchBytes);
                    var resolved = ResolveRetailBaseRom(
                        request,
                        series,
                        effectivePatchName,
                        format,
                        expectedSourceCrc32,
                        sourceSize,
                        preferJapanBase: RegionHelper.IsTranslation(request.OutputTitle ?? effectivePatchName, effectivePatchName));

                    var hasAutoMatch = resolved.BaseBytes != null && !string.IsNullOrWhiteSpace(resolved.BaseRomPath);

                    return new RomPatchInspectResultModel
                    {
                        Success = true,
                        Format = "BPS",
                        PatchFileName = effectivePatchName,
                        HasEmbeddedSourceChecksum = expectedSourceCrc32.HasValue,
                        ExpectedSourceCrc32 = expectedSourceCrc32.HasValue ? $"{expectedSourceCrc32.Value:x8}" : null,
                        ExpectedTargetCrc32 = expectedTargetCrc32.HasValue ? $"{expectedTargetCrc32.Value:x8}" : null,
                        ExpectedSourceSize = sourceSize,
                        ExpectedTargetSize = targetSize,
                        RequiresManualBaseRom = !hasAutoMatch,
                        AutoMatchedSeriesId = hasAutoMatch ? resolved.ResolvedSeries?.Id : null,
                        AutoMatchedPlatformTitle = hasAutoMatch ? resolved.ResolvedSeries?.Title : null,
                        AutoMatchedBaseEpisodeFileId = hasAutoMatch ? resolved.BaseEpisodeFileId : null,
                        AutoMatchedBaseRomPath = hasAutoMatch ? resolved.BaseRomPath : null,
                        AutoMatchedBaseRomName = hasAutoMatch ? Path.GetFileName(resolved.BaseRomPath) : null,
                        Message = hasAutoMatch
                            ? $"BPS patch matched retail base ROM '{Path.GetFileName(resolved.BaseRomPath)}' ({resolved.ResolvedSeries?.Title ?? "Library"}) via CRC32 {expectedSourceCrc32.Value:x8}."
                            : (expectedSourceCrc32.HasValue
                                ? $"BPS patch requires a retail base ROM with CRC32 {expectedSourceCrc32.Value:x8}. No matching ROM was found automatically; select the Platform and Retail Base ROM below."
                                : "BPS patch loaded. Select the Target Platform and Retail Base ROM below, then click Apply Patch.")
                    };
                }

                if (format == RomPatchFormat.Ips)
                {
                    var maxEnd = TryInspectIpsMaxEndOffset(patchBytes);
                    return new RomPatchInspectResultModel
                    {
                        Success = true,
                        Format = "IPS",
                        PatchFileName = effectivePatchName,
                        HasEmbeddedSourceChecksum = false,
                        MaxPatchEndOffset = maxEnd,
                        RequiresManualBaseRom = true,
                        Message = "IPS patch detected (IPS files do not contain a source ROM checksum). Select the Target Platform and Retail Base ROM below, then click Apply Patch."
                    };
                }

                return new RomPatchInspectResultModel
                {
                    Success = true,
                    Format = "XDELTA",
                    PatchFileName = effectivePatchName,
                    HasEmbeddedSourceChecksum = false,
                    RequiresManualBaseRom = true,
                    Message = "xdelta / VCDIFF patch detected (no embedded source ROM CRC32). Select the Target Platform and Retail Base ROM below, then click Apply Patch."
                };
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "ROM patch inspection failed");
                return new RomPatchInspectResultModel
                {
                    Success = false,
                    Message = $"Patch inspection failed: {ex.Message}"
                };
            }
        }

        public RomPatchResultModel ApplyPatchToLibrary(RomPatchRequestModel request)
        {
            if (request == null)
            {
                return new RomPatchResultModel { Success = false, Message = "Patch request cannot be null." };
            }

            try
            {
                var (patchBytes, effectivePatchName) = LoadPatchBytes(request);
                if (patchBytes == null || patchBytes.Length == 0)
                {
                    return new RomPatchResultModel
                    {
                        Success = false,
                        Message = "Unable to read .ips, .bps, or .xdelta patch content."
                    };
                }

                var format = DetectFormat(patchBytes, effectivePatchName);
                if (format == RomPatchFormat.Unknown)
                {
                    return new RomPatchResultModel
                    {
                        Success = false,
                        Message = "File is not a valid .ips, .bps, or .xdelta / VCDIFF patch."
                    };
                }

                Platform series = null;
                if (request.SeriesId.HasValue && request.SeriesId.Value > 0 && _seriesService != null)
                {
                    series = _seriesService.GetSeries(request.SeriesId.Value);
                }

                long? expectedSourceSize = null;
                uint? expectedSourceCrc32 = null;
                if (format == RomPatchFormat.Bps)
                {
                    (expectedSourceSize, _, expectedSourceCrc32, _) = TryReadBpsHeaderInfo(patchBytes);
                }

                Game resolvedTargetEpisode = null;
                if (series != null && request.TargetEpisodeId.HasValue && _episodeService != null)
                {
                    resolvedTargetEpisode = (_episodeService.GetEpisodeBySeries(series.Id) ?? new List<Game>())
                        .FirstOrDefault(e => e.Id == request.TargetEpisodeId.Value);
                }

                var preferJapanBase = resolvedTargetEpisode != null
                    ? resolvedTargetEpisode.RegionNumber == GameCatalogProxy.RegionTranslations
                    : RegionHelper.IsTranslation(request.OutputTitle ?? effectivePatchName, effectivePatchName);

                var (baseBytes, baseRomPath, baseExtension, resolvedSeries, _, resolveError, baseRomMissing) = ResolveRetailBaseRom(
                    request,
                    series,
                    effectivePatchName,
                    format,
                    expectedSourceCrc32,
                    expectedSourceSize,
                    preferJapanBase);

                series ??= resolvedSeries;

                if (baseBytes == null || baseBytes.Length == 0)
                {
                    var expectedCrcHex = expectedSourceCrc32.HasValue
                        ? $"{expectedSourceCrc32.Value:x8}"
                        : request.ExpectedBaseRomCrc32?.Trim().ToLowerInvariant();

                    return new RomPatchResultModel
                    {
                        Success = false,
                        BaseRomMissing = baseRomMissing,
                        Format = format.ToString().ToUpperInvariant(),
                        PlatformTitle = series?.Title,
                        ExpectedBaseRomCrc32 = expectedCrcHex,
                        Message = !string.IsNullOrWhiteSpace(resolveError)
                            ? resolveError
                            : (expectedSourceCrc32.HasValue
                                ? $"No matching retail base ROM with CRC32 {expectedSourceCrc32.Value:x8} was found in the platform library."
                                : "No matching retail base ROM was found. Select the Target Platform and Retail Base ROM before applying this patch.")
                    };
                }

                if (format == RomPatchFormat.Ips &&
                    !IsIpsPatchBoundsCompatibleWithSource(baseBytes, patchBytes, out var boundsReason))
                {
                    return new RomPatchResultModel
                    {
                        Success = false,
                        Format = "IPS",
                        PlatformTitle = series?.Title,
                        Message = boundsReason
                    };
                }

                var baseCrc32Hex = ComputeCrc32Uint(baseBytes, 0, baseBytes.Length).ToString("x8");
                var baseRomVerified = _datCacheService != null && _datCacheService.FindByCrc32(baseCrc32Hex) != null;

                var patchedBytes = ApplyPatch(baseBytes, patchBytes, format);
                if (patchedBytes.SequenceEqual(baseBytes))
                {
                    return new RomPatchResultModel
                    {
                        Success = false,
                        Format = format.ToString().ToUpperInvariant(),
                        PlatformTitle = series?.Title,
                        BaseRomName = Path.GetFileName(baseRomPath),
                        BaseRomPath = baseRomPath,
                        BaseRomCrc32 = baseCrc32Hex,
                        ExpectedBaseRomCrc32 = expectedSourceCrc32.HasValue ? $"{expectedSourceCrc32.Value:x8}" : request.ExpectedBaseRomCrc32?.Trim().ToLowerInvariant(),
                        BaseRomVerified = baseRomVerified,
                        Message = "Patch produced no changes to the base ROM (output is byte-for-byte identical to the source ROM). Verify the patch and base ROM are paired correctly."
                    };
                }

                var (crc32Hex, md5Hex, sha1Hex, sha256Hex) = ComputeAllHashes(patchedBytes);
                var patchedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["CRC32"] = crc32Hex,
                    ["MD5"] = md5Hex,
                    ["SHA-1"] = sha1Hex,
                    ["SHA-256"] = sha256Hex
                };

                var formatLabel = format.ToString().ToUpperInvariant();
                var baseFileName = Path.GetFileName(baseRomPath);
                var expectedCrcResult = expectedSourceCrc32.HasValue ? $"{expectedSourceCrc32.Value:x8}" : request.ExpectedBaseRomCrc32?.Trim().ToLowerInvariant();
                var outputExt = string.IsNullOrWhiteSpace(baseExtension) ? ".bin" : baseExtension;
                var provisionalTitle = !string.IsNullOrWhiteSpace(request.OutputTitle)
                    ? request.OutputTitle.Trim()
                    : Path.GetFileNameWithoutExtension(effectivePatchName ?? "Patched Game");

                var stageDir = Path.Combine(Path.GetTempPath(), "controllarr_patch_stage_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stageDir);

                try
                {
                    var stagedPath = Path.Combine(stageDir, SanitizeFileName(provisionalTitle) + outputExt);
                    File.WriteAllBytes(stagedPath, patchedBytes);

                    RomIntakeCandidate intakeCandidate = null;
                    if (_romIntakePipeline != null)
                    {
                        intakeCandidate = _romIntakePipeline.IdentifyFile(stagedPath, new RomIntakeContext
                        {
                            PreferredPlatform = series,
                            PrecomputedHashes = patchedHashes,
                            CheckLibraryDuplicates = true,
                            AllowDiscConversionVerification = false,
                            TreatNullDatCacheAsVerified = false
                        });
                    }

                    var matchedDat = intakeCandidate?.DatEntry ?? _datCacheService?.FindBestMatch(crc32Hex, md5Hex, sha1Hex, sha256Hex);
                    var verifiedInCatalog = (intakeCandidate != null &&
                                             (intakeCandidate.Status == RomIntakeStatus.Verified || intakeCandidate.Status == RomIntakeStatus.Duplicate) &&
                                             intakeCandidate.DatEntry != null) ||
                                            matchedDat != null;
                    var matchedCatalogName = intakeCandidate?.DatEntry?.GameName ?? matchedDat?.GameName;

                    var rawHackTitle = !string.IsNullOrWhiteSpace(request.OutputTitle)
                        ? request.OutputTitle.Trim()
                        : (!string.IsNullOrWhiteSpace(matchedCatalogName)
                            ? Path.GetFileNameWithoutExtension(matchedCatalogName.Replace('\\', '/'))
                            : Path.GetFileNameWithoutExtension(effectivePatchName ?? "Patched Game"));

                    var downloadFileName = SanitizeFileName(rawHackTitle) + outputExt;
                    var cleanLibraryTitle = rawHackTitle;
                    if (!verifiedInCatalog &&
                        !cleanLibraryTitle.Contains("(Hack)", StringComparison.OrdinalIgnoreCase) &&
                        !cleanLibraryTitle.Contains("[T+", StringComparison.OrdinalIgnoreCase) &&
                        !cleanLibraryTitle.Contains("Translation", StringComparison.OrdinalIgnoreCase))
                    {
                        cleanLibraryTitle = $"{cleanLibraryTitle} (Hack)";
                    }

                    var isTranslation = resolvedTargetEpisode != null
                        ? resolvedTargetEpisode.RegionNumber == GameCatalogProxy.RegionTranslations
                        : RegionHelper.IsTranslation(cleanLibraryTitle, matchedCatalogName ?? effectivePatchName);
                    var targetRegionNumber = isTranslation
                        ? GameCatalogProxy.RegionTranslations
                        : GameCatalogProxy.RegionRomHacks;
                    var targetRegionFolder = isTranslation ? "Translations" : "ROM Hacks";

                    if (verifiedInCatalog)
                    {
                        if (request.RequireDatVerification &&
                            series != null &&
                            !string.IsNullOrWhiteSpace(intakeCandidate?.PlatformSlug) &&
                            !PlatformCompatibilityValidator.IsPlatformMatch(intakeCandidate.PlatformSlug, series.TitleSlug))
                        {
                            return new RomPatchResultModel
                            {
                                Success = false,
                                Format = formatLabel,
                                PlatformTitle = series.Title,
                                BaseRomName = baseFileName,
                                BaseRomPath = baseRomPath,
                                BaseRomCrc32 = baseCrc32Hex,
                                ExpectedBaseRomCrc32 = expectedCrcResult,
                                BaseRomVerified = baseRomVerified,
                                OutputCrc32 = crc32Hex,
                                OutputSha1 = sha1Hex,
                                OutputSha256 = sha256Hex,
                                VerifiedInCatalog = false,
                                MatchedCatalogName = matchedCatalogName,
                                Message = $"Patched ROM matched '{matchedCatalogName}' on platform '{intakeCandidate.PlatformSlug}', which does not match target platform '{series.TitleSlug}'."
                            };
                        }

                        if (intakeCandidate?.Status == RomIntakeStatus.Duplicate)
                        {
                            return new RomPatchResultModel
                            {
                                Success = true,
                                Format = formatLabel,
                                PlatformTitle = (intakeCandidate.ExistingPlatform ?? series)?.Title,
                                BaseRomName = baseFileName,
                                BaseRomPath = baseRomPath,
                                BaseRomCrc32 = baseCrc32Hex,
                                ExpectedBaseRomCrc32 = expectedCrcResult,
                                BaseRomVerified = baseRomVerified,
                                OutputRomPath = intakeCandidate.DuplicateLibraryFile?.RelativePath,
                                OutputCrc32 = crc32Hex,
                                OutputSha1 = sha1Hex,
                                OutputSha256 = sha256Hex,
                                VerifiedInCatalog = true,
                                AlreadyInLibrary = true,
                                ImportedToLibrary = false,
                                MatchedCatalogName = matchedCatalogName,
                                EpisodeFileId = intakeCandidate.DuplicateLibraryFile?.Id,
                                Message = $"Applied {formatLabel} patch onto '{baseFileName}'. Verified patched ROM '{matchedCatalogName}' (CRC32: {crc32Hex}) is already in your library."
                            };
                        }

                        var targetPlatform = intakeCandidate?.ExistingPlatform ?? series;
                        string outputRomPath = null;
                        int? createdEpisodeId = null;
                        int? createdFileId = null;

                        if (_romIntakePipeline != null && targetPlatform != null && !string.IsNullOrWhiteSpace(targetPlatform.Path))
                        {
                            if (intakeCandidate == null)
                            {
                                intakeCandidate = new RomIntakeCandidate
                                {
                                    FilePath = stagedPath,
                                    FileName = Path.GetFileName(stagedPath),
                                    Size = patchedBytes.LongLength,
                                    Status = RomIntakeStatus.Verified,
                                    Hashes = patchedHashes,
                                    Crc32 = crc32Hex,
                                    Md5 = md5Hex,
                                    Sha1 = sha1Hex,
                                    Sha256 = sha256Hex,
                                    PlatformSlug = targetPlatform.TitleSlug,
                                    PlatformName = targetPlatform.Title,
                                    PlatformCatalogId = targetPlatform.CatalogId,
                                    ExistingPlatform = targetPlatform,
                                    MatchedGame = resolvedTargetEpisode,
                                    DatEntry = matchedDat,
                                    GameName = matchedCatalogName ?? cleanLibraryTitle,
                                    RegionFolder = targetRegionFolder
                                };
                            }
                            else
                            {
                                if (intakeCandidate.MatchedGame == null && resolvedTargetEpisode != null)
                                {
                                    intakeCandidate.MatchedGame = resolvedTargetEpisode;
                                }

                                if (string.IsNullOrWhiteSpace(intakeCandidate.RegionFolder))
                                {
                                    intakeCandidate.RegionFolder = targetRegionFolder;
                                }
                            }

                            var commitResult = _romIntakePipeline.CommitLibraryCandidate(intakeCandidate, targetPlatform, RomIntakeCommitMode.Move);
                            if (commitResult.Failed)
                            {
                                return new RomPatchResultModel
                                {
                                    Success = false,
                                    Format = formatLabel,
                                    PlatformTitle = targetPlatform.Title,
                                    BaseRomName = baseFileName,
                                    BaseRomPath = baseRomPath,
                                    BaseRomCrc32 = baseCrc32Hex,
                                    ExpectedBaseRomCrc32 = expectedCrcResult,
                                    BaseRomVerified = baseRomVerified,
                                    OutputCrc32 = crc32Hex,
                                    OutputSha1 = sha1Hex,
                                    OutputSha256 = sha256Hex,
                                    VerifiedInCatalog = true,
                                    MatchedCatalogName = matchedCatalogName,
                                    Message = commitResult.Error ?? "Failed to import verified patched ROM into library."
                                };
                            }

                            if (commitResult.SkippedDuplicate)
                            {
                                return new RomPatchResultModel
                                {
                                    Success = true,
                                    Format = formatLabel,
                                    PlatformTitle = targetPlatform.Title,
                                    BaseRomName = baseFileName,
                                    BaseRomPath = baseRomPath,
                                    BaseRomCrc32 = baseCrc32Hex,
                                    ExpectedBaseRomCrc32 = expectedCrcResult,
                                    BaseRomVerified = baseRomVerified,
                                    OutputRomPath = commitResult.DestinationPath,
                                    OutputCrc32 = crc32Hex,
                                    OutputSha1 = sha1Hex,
                                    OutputSha256 = sha256Hex,
                                    VerifiedInCatalog = true,
                                    AlreadyInLibrary = true,
                                    ImportedToLibrary = false,
                                    MatchedCatalogName = matchedCatalogName,
                                    Message = $"Applied {formatLabel} patch onto '{baseFileName}'. Verified patched ROM '{matchedCatalogName}' (CRC32: {crc32Hex}) is already in your library."
                                };
                            }

                            outputRomPath = commitResult.DestinationPath;
                            var importedItem = commitResult.ImportResults?.FirstOrDefault(r => r.Result == ImportResultType.Imported);
                            createdFileId = importedItem?.EpisodeFile?.Id;
                            createdEpisodeId = importedItem?.EpisodeFile?.Games?.Value?.FirstOrDefault()?.Id ?? intakeCandidate.MatchedGame?.Id;

                            if (!commitResult.UsedDirectImportApproved &&
                                !createdFileId.HasValue &&
                                !string.IsNullOrWhiteSpace(outputRomPath) &&
                                _episodeService != null &&
                                _mediaFileService != null)
                            {
                                var (epId, fileId) = RegisterPatchedRomInLibrary(
                                    targetPlatform,
                                    cleanLibraryTitle,
                                    outputRomPath,
                                    patchedBytes.LongLength,
                                    request.TargetEpisodeId,
                                    targetRegionNumber);
                                createdEpisodeId = epId;
                                createdFileId = fileId;
                            }
                        }
                        else if (targetPlatform != null && !string.IsNullOrWhiteSpace(targetPlatform.Path))
                        {
                            var romHacksFolder = Path.Combine(targetPlatform.Path, targetRegionFolder);
                            Directory.CreateDirectory(romHacksFolder);

                            outputRomPath = Path.Combine(romHacksFolder, SanitizeFileName(cleanLibraryTitle) + outputExt);
                            File.WriteAllBytes(outputRomPath, patchedBytes);

                            var (epId, fileId) = RegisterPatchedRomInLibrary(
                                targetPlatform,
                                cleanLibraryTitle,
                                outputRomPath,
                                patchedBytes.LongLength,
                                request.TargetEpisodeId,
                                targetRegionNumber);
                            createdEpisodeId = epId;
                            createdFileId = fileId;
                        }
                        else if (!string.IsNullOrWhiteSpace(baseRomPath))
                        {
                            var parentDir = Path.GetDirectoryName(baseRomPath) ?? Directory.GetCurrentDirectory();
                            var romHacksFolder = Path.Combine(parentDir, targetRegionFolder);
                            Directory.CreateDirectory(romHacksFolder);

                            outputRomPath = Path.Combine(romHacksFolder, SanitizeFileName(cleanLibraryTitle) + outputExt);
                            File.WriteAllBytes(outputRomPath, patchedBytes);
                        }

                        var verifiedPlatformQualifier = targetPlatform != null ? $" ({targetPlatform.Title})" : string.Empty;
                        return new RomPatchResultModel
                        {
                            Success = true,
                            Format = formatLabel,
                            PlatformTitle = targetPlatform?.Title,
                            BaseRomName = baseFileName,
                            BaseRomPath = baseRomPath,
                            BaseRomCrc32 = baseCrc32Hex,
                            ExpectedBaseRomCrc32 = expectedCrcResult,
                            BaseRomVerified = baseRomVerified,
                            OutputRomPath = outputRomPath,
                            OutputCrc32 = crc32Hex,
                            OutputSha1 = sha1Hex,
                            OutputSha256 = sha256Hex,
                            VerifiedInCatalog = true,
                            ImportedToLibrary = true,
                            MatchedCatalogName = matchedCatalogName,
                            EpisodeId = createdEpisodeId,
                            EpisodeFileId = createdFileId,
                            Message = $"Applied {formatLabel} patch onto '{baseFileName}'{verifiedPlatformQualifier}. Verified '{matchedCatalogName}' (CRC32: {crc32Hex}) and imported into your library without modifying the retail file."
                        };
                    }

                    if (request.DownloadIfUnverified)
                    {
                        var token = StorePatchedDownload(stagedPath, downloadFileName, outputExt);
                        return new RomPatchResultModel
                        {
                            Success = true,
                            Format = formatLabel,
                            PlatformTitle = series?.Title,
                            BaseRomName = baseFileName,
                            BaseRomPath = baseRomPath,
                            BaseRomCrc32 = baseCrc32Hex,
                            ExpectedBaseRomCrc32 = expectedCrcResult,
                            BaseRomVerified = baseRomVerified,
                            OutputRomPath = null,
                            OutputCrc32 = crc32Hex,
                            OutputSha1 = sha1Hex,
                            OutputSha256 = sha256Hex,
                            VerifiedInCatalog = false,
                            ImportedToLibrary = false,
                            DownloadReady = true,
                            DownloadToken = token,
                            DownloadFileName = downloadFileName,
                            Message = $"Applied {formatLabel} patch onto '{baseFileName}'. The patched ROM (CRC32: {crc32Hex}) is not in the verified DAT catalogs, so it was not added to your library and is downloading as '{downloadFileName}'."
                        };
                    }

                    if (request.RequireDatVerification)
                    {
                        return new RomPatchResultModel
                        {
                            Success = false,
                            Format = formatLabel,
                            PlatformTitle = series?.Title,
                            BaseRomName = baseFileName,
                            BaseRomPath = baseRomPath,
                            BaseRomCrc32 = baseCrc32Hex,
                            ExpectedBaseRomCrc32 = expectedCrcResult,
                            BaseRomVerified = baseRomVerified,
                            OutputCrc32 = crc32Hex,
                            OutputSha1 = sha1Hex,
                            OutputSha256 = sha256Hex,
                            VerifiedInCatalog = false,
                            Message = $"Patched ROM (CRC32: {crc32Hex}) did not match any verified DAT catalog entry after applying {formatLabel} patch onto '{baseFileName}'; rejecting unverified output."
                        };
                    }

                    string legacyOutputPath = null;
                    int? legacyEpisodeId = null;
                    int? legacyFileId = null;

                    if (series != null && !string.IsNullOrWhiteSpace(series.Path))
                    {
                        var romHacksFolder = Path.Combine(series.Path, targetRegionFolder);
                        Directory.CreateDirectory(romHacksFolder);

                        legacyOutputPath = Path.Combine(romHacksFolder, SanitizeFileName(cleanLibraryTitle) + outputExt);
                        File.WriteAllBytes(legacyOutputPath, patchedBytes);

                        var (epId, fileId) = RegisterPatchedRomInLibrary(
                            series,
                            cleanLibraryTitle,
                            legacyOutputPath,
                            patchedBytes.LongLength,
                            request.TargetEpisodeId,
                            targetRegionNumber);
                        legacyEpisodeId = epId;
                        legacyFileId = fileId;
                    }
                    else if (!string.IsNullOrWhiteSpace(baseRomPath))
                    {
                        var parentDir = Path.GetDirectoryName(baseRomPath) ?? Directory.GetCurrentDirectory();
                        var romHacksFolder = Path.Combine(parentDir, targetRegionFolder);
                        Directory.CreateDirectory(romHacksFolder);

                        legacyOutputPath = Path.Combine(romHacksFolder, SanitizeFileName(cleanLibraryTitle) + outputExt);
                        File.WriteAllBytes(legacyOutputPath, patchedBytes);
                    }

                    var platformQualifier = series != null ? $" ({series.Title})" : string.Empty;
                    return new RomPatchResultModel
                    {
                        Success = true,
                        Format = formatLabel,
                        PlatformTitle = series?.Title,
                        BaseRomName = baseFileName,
                        BaseRomPath = baseRomPath,
                        BaseRomCrc32 = baseCrc32Hex,
                        ExpectedBaseRomCrc32 = expectedCrcResult,
                        BaseRomVerified = baseRomVerified,
                        OutputRomPath = legacyOutputPath,
                        OutputCrc32 = crc32Hex,
                        OutputSha1 = sha1Hex,
                        OutputSha256 = sha256Hex,
                        VerifiedInCatalog = false,
                        ImportedToLibrary = true,
                        MatchedCatalogName = null,
                        EpisodeId = legacyEpisodeId,
                        EpisodeFileId = legacyFileId,
                        Message = $"Applied {formatLabel} patch onto '{baseFileName}'{platformQualifier} and created '{Path.GetFileName(legacyOutputPath)}' (CRC32: {crc32Hex}) in {targetRegionFolder} without modifying the retail file."
                    };
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(stageDir))
                        {
                            Directory.Delete(stageDir, true);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.Debug(ex, "Unable to clean up temporary ROM patch staging directory {0}", stageDir);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "ROM patching failed");
                return new RomPatchResultModel
                {
                    Success = false,
                    Message = $"Patch application failed: {ex.Message}"
                };
            }
        }

        internal static bool IsIpsPatchBoundsCompatibleWithSource(byte[] sourceBytes, byte[] patchBytes, out string reason)
        {
            reason = null;
            if (sourceBytes == null || sourceBytes.Length < 1024 || patchBytes == null || patchBytes.Length < 8)
            {
                return true;
            }

            if (patchBytes[0] != (byte)'P' ||
                patchBytes[1] != (byte)'A' ||
                patchBytes[2] != (byte)'T' ||
                patchBytes[3] != (byte)'C' ||
                patchBytes[4] != (byte)'H')
            {
                return true;
            }

            var pos = 5;
            var hasRecord = false;
            var minOffset = long.MaxValue;
            long maxEndOffset = 0;

            while (pos + 3 <= patchBytes.Length)
            {
                if (patchBytes[pos] == (byte)'E' &&
                    patchBytes[pos + 1] == (byte)'O' &&
                    patchBytes[pos + 2] == (byte)'F')
                {
                    break;
                }

                if (pos + 5 > patchBytes.Length)
                {
                    return true;
                }

                var offset = (patchBytes[pos] << 16) | (patchBytes[pos + 1] << 8) | patchBytes[pos + 2];
                var size = (patchBytes[pos + 3] << 8) | patchBytes[pos + 4];
                pos += 5;

                long endOffset;
                if (size == 0)
                {
                    if (pos + 3 > patchBytes.Length)
                    {
                        return true;
                    }

                    var rleCount = (patchBytes[pos] << 8) | patchBytes[pos + 1];
                    pos += 3;
                    endOffset = offset + rleCount;
                }
                else
                {
                    if (pos + size > patchBytes.Length)
                    {
                        return true;
                    }

                    pos += size;
                    endOffset = offset + size;
                }

                hasRecord = true;
                if (offset < minOffset)
                {
                    minOffset = offset;
                }

                if (endOffset > maxEndOffset)
                {
                    maxEndOffset = endOffset;
                }
            }

            if (!hasRecord)
            {
                return true;
            }

            if (minOffset >= sourceBytes.Length)
            {
                reason = $"IPS patch starts at offset 0x{minOffset:X} past the end of the {sourceBytes.Length} byte base ROM; rejecting likely wrong-game/wrong-platform patch.";
                return false;
            }

            if (maxEndOffset > sourceBytes.Length * 4L)
            {
                reason = $"IPS patch expands {sourceBytes.Length} byte base ROM to {maxEndOffset} bytes (>4x); rejecting likely wrong-game/wrong-platform patch.";
                return false;
            }

            return true;
        }

        private static byte[] ApplyIpsPatch(byte[] sourceBytes, byte[] patchBytes)
        {
            if (patchBytes.Length < 8 ||
                patchBytes[0] != (byte)'P' ||
                patchBytes[1] != (byte)'A' ||
                patchBytes[2] != (byte)'T' ||
                patchBytes[3] != (byte)'C' ||
                patchBytes[4] != (byte)'H')
            {
                throw new InvalidDataException("Invalid IPS header: missing 'PATCH' signature.");
            }

            var output = new List<byte>(sourceBytes);
            var pos = 5;

            while (pos + 3 <= patchBytes.Length)
            {
                if (patchBytes[pos] == (byte)'E' &&
                    patchBytes[pos + 1] == (byte)'O' &&
                    patchBytes[pos + 2] == (byte)'F')
                {
                    pos += 3;

                    // Optional 3-byte truncation length after EOF
                    if (pos + 3 <= patchBytes.Length)
                    {
                        var truncateLen = (patchBytes[pos] << 16) | (patchBytes[pos + 1] << 8) | patchBytes[pos + 2];
                        if (truncateLen >= 0 && truncateLen < output.Count)
                        {
                            output.RemoveRange(truncateLen, output.Count - truncateLen);
                        }
                    }

                    return output.ToArray();
                }

                if (pos + 5 > patchBytes.Length)
                {
                    throw new InvalidDataException("Truncated IPS record header.");
                }

                var offset = (patchBytes[pos] << 16) | (patchBytes[pos + 1] << 8) | patchBytes[pos + 2];
                var size = (patchBytes[pos + 3] << 8) | patchBytes[pos + 4];
                pos += 5;

                if (size == 0)
                {
                    if (pos + 3 > patchBytes.Length)
                    {
                        throw new InvalidDataException("Truncated IPS RLE record.");
                    }

                    var rleCount = (patchBytes[pos] << 8) | patchBytes[pos + 1];
                    var rleByte = patchBytes[pos + 2];
                    pos += 3;

                    EnsureCapacity(output, offset + rleCount);
                    for (var i = 0; i < rleCount; i++)
                    {
                        output[offset + i] = rleByte;
                    }
                }
                else
                {
                    if (pos + size > patchBytes.Length)
                    {
                        throw new InvalidDataException("Truncated IPS data payload.");
                    }

                    EnsureCapacity(output, offset + size);
                    for (var i = 0; i < size; i++)
                    {
                        output[offset + i] = patchBytes[pos + i];
                    }

                    pos += size;
                }
            }

            throw new InvalidDataException("Invalid IPS patch: missing 'EOF' marker.");
        }

        private static byte[] ApplyBpsPatch(byte[] sourceBytes, byte[] patchBytes)
        {
            if (patchBytes.Length < 16 ||
                patchBytes[0] != (byte)'B' ||
                patchBytes[1] != (byte)'P' ||
                patchBytes[2] != (byte)'S' ||
                patchBytes[3] != (byte)'1')
            {
                throw new InvalidDataException("Invalid BPS header: missing 'BPS1' signature.");
            }

            var expectedSourceCrc = BitConverter.ToUInt32(patchBytes, patchBytes.Length - 12);
            var expectedTargetCrc = BitConverter.ToUInt32(patchBytes, patchBytes.Length - 8);
            var expectedPatchCrc = BitConverter.ToUInt32(patchBytes, patchBytes.Length - 4);

            var actualPatchCrc = ComputeCrc32Uint(patchBytes, 0, patchBytes.Length - 4);
            if (actualPatchCrc != expectedPatchCrc)
            {
                throw new InvalidDataException($"BPS patch CRC32 mismatch (expected {expectedPatchCrc:x8}, got {actualPatchCrc:x8}).");
            }

            var actualSourceCrc = ComputeCrc32Uint(sourceBytes, 0, sourceBytes.Length);
            if (actualSourceCrc != expectedSourceCrc)
            {
                throw new InvalidDataException($"BPS source ROM CRC32 mismatch (expected {expectedSourceCrc:x8}, got {actualSourceCrc:x8}).");
            }

            var pos = 4;
            var sourceSize = ReadBpsVarInt(patchBytes, ref pos);
            var targetSize = ReadBpsVarInt(patchBytes, ref pos);
            var metadataSize = ReadBpsVarInt(patchBytes, ref pos);

            if (sourceSize != sourceBytes.LongLength)
            {
                throw new InvalidDataException($"BPS source ROM size mismatch (expected {sourceSize}, got {sourceBytes.LongLength}).");
            }

            pos += (int)metadataSize;

            var targetBytes = new byte[targetSize];
            var outputOffset = 0;
            var sourceRelativeOffset = 0;
            var targetRelativeOffset = 0;
            var bodyEnd = patchBytes.Length - 12;

            while (pos < bodyEnd)
            {
                var action = ReadBpsVarInt(patchBytes, ref pos);
                var length = (int)(action >> 2) + 1;
                var mode = (int)(action & 3);

                switch (mode)
                {
                    case 0: // SourceRead
                        for (var i = 0; i < length; i++)
                        {
                            targetBytes[outputOffset] = sourceBytes[outputOffset];
                            outputOffset++;
                        }

                        break;
                    case 1: // TargetRead
                        for (var i = 0; i < length; i++)
                        {
                            targetBytes[outputOffset++] = patchBytes[pos++];
                        }

                        break;
                    case 2: // SourceCopy
                    {
                        var offsetData = ReadBpsVarInt(patchBytes, ref pos);
                        var negative = (offsetData & 1) != 0;
                        var delta = (int)(offsetData >> 1);
                        sourceRelativeOffset += negative ? -delta : delta;

                        for (var i = 0; i < length; i++)
                        {
                            targetBytes[outputOffset++] = sourceBytes[sourceRelativeOffset++];
                        }

                        break;
                    }

                    case 3: // TargetCopy
                    {
                        var offsetData = ReadBpsVarInt(patchBytes, ref pos);
                        var negative = (offsetData & 1) != 0;
                        var delta = (int)(offsetData >> 1);
                        targetRelativeOffset += negative ? -delta : delta;

                        for (var i = 0; i < length; i++)
                        {
                            targetBytes[outputOffset++] = targetBytes[targetRelativeOffset++];
                        }

                        break;
                    }
                }
            }

            var actualTargetCrc = ComputeCrc32Uint(targetBytes, 0, targetBytes.Length);
            if (actualTargetCrc != expectedTargetCrc)
            {
                throw new InvalidDataException($"BPS target ROM CRC32 mismatch after patching (expected {expectedTargetCrc:x8}, got {actualTargetCrc:x8}).");
            }

            return targetBytes;
        }

        private static byte[] ApplyVcdiffPatch(byte[] sourceBytes, byte[] patchBytes)
        {
            if (patchBytes.Length < 5 ||
                patchBytes[0] != 0xD6 ||
                patchBytes[1] != 0xC3 ||
                patchBytes[2] != 0xC4 ||
                patchBytes[3] != 0x00)
            {
                throw new InvalidDataException("Invalid xdelta/VCDIFF header: missing VCDIFF magic signature.");
            }

            var pos = 4;
            var hdrIndicator = patchBytes[pos++];

            if ((hdrIndicator & 0x01) != 0)
            {
                throw new InvalidDataException("Secondary VCDIFF compressors are not supported.");
            }

            if ((hdrIndicator & 0x02) != 0)
            {
                var codeTableLen = ReadVcdiffVarInt(patchBytes, ref pos);
                pos += codeTableLen;
            }

            if ((hdrIndicator & 0x04) != 0)
            {
                var appHeaderLen = ReadVcdiffVarInt(patchBytes, ref pos);
                pos += appHeaderLen;
            }

            using (var outputStream = new MemoryStream())
            {
                while (pos < patchBytes.Length)
                {
                    var winIndicator = patchBytes[pos++];
                    var hasSourceSegment = (winIndicator & 0x01) != 0;
                    var hasTargetSegment = (winIndicator & 0x02) != 0;
                    var hasAdler32 = (winIndicator & 0x04) != 0;

                    var segmentLength = 0;
                    var segmentPosition = 0;

                    if (hasSourceSegment || hasTargetSegment)
                    {
                        segmentLength = ReadVcdiffVarInt(patchBytes, ref pos);
                        segmentPosition = ReadVcdiffVarInt(patchBytes, ref pos);

                        if (segmentLength < 0 || segmentPosition < 0)
                        {
                            throw new InvalidDataException("Invalid negative xdelta/VCDIFF segment bounds.");
                        }

                        if (hasSourceSegment && (long)segmentPosition + segmentLength > sourceBytes.Length)
                        {
                            throw new InvalidDataException($"xdelta/VCDIFF source segment (offset {segmentPosition}, length {segmentLength}) exceeds base ROM size ({sourceBytes.Length} bytes). The selected base ROM does not match this patch.");
                        }

                        if (hasTargetSegment && (long)segmentPosition + segmentLength > outputStream.Length)
                        {
                            throw new InvalidDataException($"xdelta/VCDIFF target segment (offset {segmentPosition}, length {segmentLength}) exceeds current output size ({outputStream.Length} bytes).");
                        }
                    }

                    var deltaEncodingLength = ReadVcdiffVarInt(patchBytes, ref pos);
                    var windowEnd = pos + deltaEncodingLength;
                    if (deltaEncodingLength < 0 || windowEnd > patchBytes.Length)
                    {
                        throw new InvalidDataException("xdelta/VCDIFF window delta encoding exceeds patch length.");
                    }

                    var targetWindowLength = ReadVcdiffVarInt(patchBytes, ref pos);
                    if (targetWindowLength < 0)
                    {
                        throw new InvalidDataException("xdelta/VCDIFF target window length cannot be negative.");
                    }

                    var deltaIndicator = patchBytes[pos++];
                    if (deltaIndicator != 0)
                    {
                        throw new InvalidDataException("Compressed VCDIFF delta sections are not supported.");
                    }

                    var dataLen = ReadVcdiffVarInt(patchBytes, ref pos);
                    var instLen = ReadVcdiffVarInt(patchBytes, ref pos);
                    var addrLen = ReadVcdiffVarInt(patchBytes, ref pos);
                    if (dataLen < 0 || instLen < 0 || addrLen < 0)
                    {
                        throw new InvalidDataException("xdelta/VCDIFF window section length cannot be negative.");
                    }

                    uint? expectedAdler = null;
                    if (hasAdler32)
                    {
                        if (pos + 4 > windowEnd)
                        {
                            throw new InvalidDataException("Truncated xdelta/VCDIFF window Adler32 checksum.");
                        }

                        expectedAdler = ((uint)patchBytes[pos] << 24) |
                                        ((uint)patchBytes[pos + 1] << 16) |
                                        ((uint)patchBytes[pos + 2] << 8) |
                                        patchBytes[pos + 3];
                        pos += 4;
                    }

                    var dataPos = pos;
                    var instPos = dataPos + dataLen;
                    var instEnd = instPos + instLen;
                    if (instEnd > windowEnd || instEnd + addrLen > windowEnd)
                    {
                        throw new InvalidDataException("xdelta/VCDIFF window sections exceed window boundary.");
                    }

                    var addrPos = instEnd;

                    var targetWindow = new byte[targetWindowLength];
                    var targetOffset = 0;
                    var cache = new VcdiffAddressCache();

                    var currentOutBytes = hasTargetSegment ? outputStream.ToArray() : null;

                    while (instPos < instEnd)
                    {
                        var opcode = patchBytes[instPos++];
                        var pair = DefaultVcdiffCodeTable[opcode];

                        ExecuteVcdiffInstruction(
                            pair.First,
                            patchBytes,
                            sourceBytes,
                            currentOutBytes,
                            hasSourceSegment,
                            hasTargetSegment,
                            segmentLength,
                            segmentPosition,
                            targetWindow,
                            ref targetOffset,
                            ref dataPos,
                            ref instPos,
                            ref addrPos,
                            cache);

                        if (pair.Second.Type != VcdiffOpType.Noop)
                        {
                            ExecuteVcdiffInstruction(
                                pair.Second,
                                patchBytes,
                                sourceBytes,
                                currentOutBytes,
                                hasSourceSegment,
                                hasTargetSegment,
                                segmentLength,
                                segmentPosition,
                                targetWindow,
                                ref targetOffset,
                                ref dataPos,
                                ref instPos,
                                ref addrPos,
                                cache);
                        }
                    }

                    if (expectedAdler.HasValue)
                    {
                        var actualAdler = ComputeAdler32(targetWindow);
                        if (actualAdler != expectedAdler.Value)
                        {
                            throw new InvalidDataException($"xdelta/VCDIFF window Adler32 mismatch (expected {expectedAdler.Value:x8}, got {actualAdler:x8}).");
                        }
                    }

                    outputStream.Write(targetWindow, 0, targetWindow.Length);
                    pos = windowEnd;
                }

                return outputStream.ToArray();
            }
        }

        private (byte[] PatchBytes, string PatchName) LoadPatchBytes(RomPatchRequestModel request)
        {
            if (!string.IsNullOrWhiteSpace(request.PatchBase64Content))
            {
                var rawBase64 = request.PatchBase64Content.Trim();
                var commaIdx = rawBase64.IndexOf(',');
                if (commaIdx >= 0)
                {
                    rawBase64 = rawBase64.Substring(commaIdx + 1);
                }

                var decoded = Convert.FromBase64String(rawBase64);
                return ExtractPatchFromArchiveIfNeeded(decoded, request.PatchFileName ?? "patch.bps");
            }

            if (!string.IsNullOrWhiteSpace(request.PatchFilePath) && File.Exists(request.PatchFilePath))
            {
                var rawBytes = File.ReadAllBytes(request.PatchFilePath);
                return ExtractPatchFromArchiveIfNeeded(rawBytes, Path.GetFileName(request.PatchFilePath));
            }

            return (null, null);
        }

        private (byte[] PatchBytes, string PatchName) ExtractPatchFromArchiveIfNeeded(byte[] rawBytes, string fileName)
        {
            if (rawBytes == null || rawBytes.Length == 0)
            {
                return (rawBytes, fileName);
            }

            var isZipMagic = rawBytes.Length >= 4 &&
                             rawBytes[0] == 0x50 && rawBytes[1] == 0x4B && rawBytes[2] == 0x03 && rawBytes[3] == 0x04;
            var isSevenZipMagic = rawBytes.Length >= 6 &&
                                  rawBytes[0] == 0x37 && rawBytes[1] == 0x7A && rawBytes[2] == 0xBC &&
                                  rawBytes[3] == 0xAF && rawBytes[4] == 0x27 && rawBytes[5] == 0x1C;
            var isRarMagic = rawBytes.Length >= 4 &&
                             rawBytes[0] == 0x52 && rawBytes[1] == 0x61 && rawBytes[2] == 0x72 && rawBytes[3] == 0x21;

            if (isZipMagic)
            {
                using (var ms = new MemoryStream(rawBytes))
                using (var archive = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    var patchEntry = archive.Entries
                        .Where(e => e.Length > 0 &&
                                    IsPatchFile(e.Name) &&
                                    !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name))
                        .OrderBy(e => GetPatchFormatPriority(e.Name))
                        .FirstOrDefault();

                    if (patchEntry != null)
                    {
                        using (var entryStream = patchEntry.Open())
                        using (var outMs = new MemoryStream())
                        {
                            entryStream.CopyTo(outMs);
                            return (outMs.ToArray(), patchEntry.Name);
                        }
                    }
                }
            }
            else if (isSevenZipMagic || isRarMagic || IsArchiveExtension(Path.GetExtension(fileName)))
            {
                try
                {
                    using (var ms = new MemoryStream(rawBytes))
                    using (var archive = ArchiveFactory.OpenArchive(ms))
                    {
                        var patchEntry = archive.Entries
                            .Where(e => !e.IsDirectory &&
                                        e.Size > 0 &&
                                        !string.IsNullOrWhiteSpace(e.Key) &&
                                        IsPatchFile(e.Key) &&
                                        !ArchiveRepackService.IsJunkEntry(e.Key, Path.GetFileName(e.Key)))
                            .OrderBy(e => GetPatchFormatPriority(e.Key))
                            .FirstOrDefault();

                        if (patchEntry != null)
                        {
                            using (var entryStream = patchEntry.OpenEntryStream())
                            using (var outMs = new MemoryStream())
                            {
                                entryStream.CopyTo(outMs);
                                return (outMs.ToArray(), Path.GetFileName(patchEntry.Key));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Unable to inspect archive '{0}' for patch files", fileName);
                }
            }

            return (rawBytes, fileName);
        }

        private static int GetPatchFormatPriority(string patchFileName)
        {
            var ext = Path.GetExtension(patchFileName ?? string.Empty)?.ToLowerInvariant();
            return ext switch
            {
                ".bps" => 1,
                ".ips" => 2,
                ".xdelta" => 3,
                ".vcdiff" => 4,
                _ => 99
            };
        }

        private (byte[] BaseBytes, string BaseRomPath, string BaseExtension, Platform ResolvedSeries, int? BaseEpisodeFileId, string ErrorMessage, bool BaseRomMissing) ResolveRetailBaseRom(
            RomPatchRequestModel request,
            Platform series,
            string patchFileName,
            RomPatchFormat format,
            uint? expectedSourceCrc32,
            long? expectedSourceSize,
            bool preferJapanBase = false)
        {
            if (!string.IsNullOrWhiteSpace(request.BaseRomPath))
            {
                if (!File.Exists(request.BaseRomPath))
                {
                    return (null, null, null, series, null, $"Specified retail base ROM file does not exist: '{request.BaseRomPath}'.", false);
                }

                var rawExt = Path.GetExtension(request.BaseRomPath);
                if (NonPatchableCompressedDiscExtensions.Contains(rawExt))
                {
                    return (null, null, null, series, null,
                        $"'{Path.GetFileName(request.BaseRomPath)}' is a compressed disc container ({rawExt}) and cannot be patched directly. Decompress to a raw image or select an uncompressed retail ROM.",
                        false);
                }

                var (bytes, ext) = ReadRomBytesAndExtension(request.BaseRomPath);
                if (bytes == null || bytes.Length == 0)
                {
                    return (null, null, null, series, null, $"Unable to read ROM data from '{Path.GetFileName(request.BaseRomPath)}'.", false);
                }

                if (!ValidateBaseRomCompatibility(request.BaseRomPath, ext, bytes.LongLength, format, out var compatError))
                {
                    return (null, null, null, series, null, compatError, false);
                }

                if (expectedSourceCrc32.HasValue)
                {
                    if (!TryMatchBpsSourceBytes(bytes, ext, expectedSourceCrc32.Value, expectedSourceSize, out var matchedBytes, out var actualCrc))
                    {
                        return (null, null, null, series, null,
                            $"Selected base ROM '{Path.GetFileName(request.BaseRomPath)}' has CRC32 {actualCrc:x8}, which does not match expected BPS source CRC32 {expectedSourceCrc32.Value:x8}.",
                            false);
                    }

                    bytes = matchedBytes;
                }

                if (!VerifyExpectedBaseChecksums(bytes, Path.GetFileName(request.BaseRomPath), request, out var hintError))
                {
                    return (null, null, null, series, null, hintError, false);
                }

                var resolvedOwner = series ?? ResolveSeriesByPathPrefix(request.BaseRomPath);
                return (bytes, request.BaseRomPath, ext, resolvedOwner, null, null, false);
            }

            if (request.BaseEpisodeFileId.HasValue && request.BaseEpisodeFileId.Value > 0)
            {
                var explicitCandidates = new List<Platform>();
                if (series != null)
                {
                    explicitCandidates.Add(series);
                }
                else if (_seriesService != null)
                {
                    explicitCandidates.AddRange(_seriesService.GetAllSeries());
                }

                foreach (var candidateSeries in explicitCandidates)
                {
                    if (candidateSeries == null || string.IsNullOrWhiteSpace(candidateSeries.Path))
                    {
                        continue;
                    }

                    var candidateFiles = _mediaFileService?.GetFilesBySeries(candidateSeries.Id) ?? new List<RomFile>();
                    var explicitFile = candidateFiles.FirstOrDefault(f => f.Id == request.BaseEpisodeFileId.Value);
                    if (explicitFile == null)
                    {
                        continue;
                    }

                    var fullPath = Path.Combine(candidateSeries.Path, explicitFile.RelativePath);
                    if (!File.Exists(fullPath))
                    {
                        return (null, null, null, candidateSeries, explicitFile.Id, $"Selected retail base ROM file does not exist on disk: '{fullPath}'.", false);
                    }

                    var rawExt = Path.GetExtension(fullPath);
                    if (NonPatchableCompressedDiscExtensions.Contains(rawExt))
                    {
                        return (null, null, null, candidateSeries, explicitFile.Id,
                            $"'{Path.GetFileName(fullPath)}' is a compressed disc container ({rawExt}) and cannot be patched directly. Decompress to a raw image or select an uncompressed retail ROM.",
                            false);
                    }

                    var (bytes, ext) = ReadRomBytesAndExtension(fullPath);
                    if (bytes == null || bytes.Length == 0)
                    {
                        return (null, null, null, candidateSeries, explicitFile.Id, $"Unable to read ROM data from '{Path.GetFileName(fullPath)}'.", false);
                    }

                    if (!ValidateBaseRomCompatibility(fullPath, ext, bytes.LongLength, format, out var compatError))
                    {
                        return (null, null, null, candidateSeries, explicitFile.Id, compatError, false);
                    }

                    if (expectedSourceCrc32.HasValue)
                    {
                        if (!TryMatchBpsSourceBytes(bytes, ext, expectedSourceCrc32.Value, expectedSourceSize, out var matchedBytes, out var actualCrc))
                        {
                            return (null, null, null, candidateSeries, explicitFile.Id,
                                $"Selected base ROM '{Path.GetFileName(fullPath)}' has CRC32 {actualCrc:x8}, which does not match expected BPS source CRC32 {expectedSourceCrc32.Value:x8}.",
                                false);
                        }

                        bytes = matchedBytes;
                    }

                    if (!VerifyExpectedBaseChecksums(bytes, Path.GetFileName(fullPath), request, out var hintError))
                    {
                        return (null, null, null, candidateSeries, explicitFile.Id, hintError, false);
                    }

                    return (bytes, fullPath, ext, candidateSeries, explicitFile.Id, null, false);
                }

                return (null, null, null, series, request.BaseEpisodeFileId, "The selected retail base ROM could not be found in the library.", false);
            }

            if (expectedSourceCrc32.HasValue)
            {
                var candidateSeriesList = new List<Platform>();
                if (series != null)
                {
                    candidateSeriesList.Add(series);
                }
                else if (_seriesService != null)
                {
                    candidateSeriesList.AddRange(_seriesService.GetAllSeries());
                }

                foreach (var candidateSeries in candidateSeriesList)
                {
                    if (candidateSeries == null || string.IsNullOrWhiteSpace(candidateSeries.Path))
                    {
                        continue;
                    }

                    var files = _mediaFileService?.GetFilesBySeries(candidateSeries.Id) ?? new List<RomFile>();
                    var retailFiles = files
                        .Where(f => f.RegionNumber >= 1 && f.RegionNumber <= 4)
                        .ToList();

                    foreach (var retailFile in retailFiles)
                    {
                        var fullPath = Path.Combine(candidateSeries.Path, retailFile.RelativePath);
                        if (!File.Exists(fullPath))
                        {
                            continue;
                        }

                        var rawExt = Path.GetExtension(fullPath);
                        if (NonPatchableCompressedDiscExtensions.Contains(rawExt))
                        {
                            continue;
                        }

                        if (!IsArchiveExtension(rawExt) && expectedSourceSize.HasValue)
                        {
                            var fileInfo = new FileInfo(fullPath);
                            var isSnesHeaderCandidate = (string.Equals(rawExt, ".sfc", StringComparison.OrdinalIgnoreCase) ||
                                                         string.Equals(rawExt, ".smc", StringComparison.OrdinalIgnoreCase)) &&
                                                        fileInfo.Length - 512 == expectedSourceSize.Value;
                            if (fileInfo.Length != expectedSourceSize.Value && !isSnesHeaderCandidate)
                            {
                                continue;
                            }
                        }

                        var (bytes, ext) = ReadRomBytesAndExtension(fullPath);
                        if (bytes == null || bytes.Length == 0)
                        {
                            continue;
                        }

                        if (TryMatchBpsSourceBytes(bytes, ext, expectedSourceCrc32.Value, expectedSourceSize, out var matchedBytes, out _))
                        {
                            return (matchedBytes, fullPath, ext, candidateSeries, retailFile.Id, null, false);
                        }
                    }
                }

                return (null, null, null, series, null,
                    $"No matching retail base ROM with CRC32 {expectedSourceCrc32.Value:x8} was found in the platform library.",
                    true);
            }

            // IPS and xdelta patches have no embedded source CRC32: never scan or fall back blindly across unrelated platforms.
            if (series == null)
            {
                return (null, null, null, null, null,
                    "IPS and xdelta patches do not contain a source ROM checksum. Please select the target Platform and Retail Base ROM before applying this patch.",
                    false);
            }

            if (string.IsNullOrWhiteSpace(series.Path))
            {
                return (null, null, null, series, null, $"Platform '{series.Title}' does not have a valid library folder path.", true);
            }

            var platformFiles = _mediaFileService?.GetFilesBySeries(series.Id) ?? new List<RomFile>();
            var patchableRetailFiles = platformFiles
                .Where(f => f.RegionNumber >= 1 && f.RegionNumber <= 4)
                .Select(f => (File: f, FullPath: Path.Combine(series.Path, f.RelativePath)))
                .Where(x => File.Exists(x.FullPath))
                .Where(x =>
                {
                    var ext = Path.GetExtension(x.FullPath);
                    if (NonPatchableCompressedDiscExtensions.Contains(ext))
                    {
                        return false;
                    }

                    if (format == RomPatchFormat.Ips)
                    {
                        if (OpticalDiscExtensionsForIps.Contains(ext))
                        {
                            return false;
                        }

                        if (!IsArchiveExtension(ext) && new FileInfo(x.FullPath).Length > MaxIpsRomBytes)
                        {
                            return false;
                        }
                    }

                    return true;
                })
                .ToList();

            var expectedHintCrc32 = request.ExpectedBaseRomCrc32?.Trim().ToLowerInvariant();
            var expectedHintMd5 = request.ExpectedBaseRomMd5?.Trim().ToLowerInvariant();
            var expectedHintSha1 = request.ExpectedBaseRomSha1?.Trim().ToLowerInvariant();
            var hasMetadataChecksums = !string.IsNullOrWhiteSpace(expectedHintCrc32) ||
                                       !string.IsNullOrWhiteSpace(expectedHintMd5) ||
                                       !string.IsNullOrWhiteSpace(expectedHintSha1);

            if (hasMetadataChecksums)
            {
                foreach (var candidate in patchableRetailFiles)
                {
                    var (bytes, ext) = ReadRomBytesAndExtension(candidate.FullPath);
                    if (bytes == null || bytes.Length == 0 ||
                        !ValidateBaseRomCompatibility(candidate.FullPath, ext, bytes.LongLength, format, out _))
                    {
                        continue;
                    }

                    var (crcHex, md5Hex, sha1Hex, _) = ComputeAllHashes(bytes);
                    var crcMatches = !string.IsNullOrWhiteSpace(expectedHintCrc32) && string.Equals(crcHex, expectedHintCrc32, StringComparison.OrdinalIgnoreCase);
                    var md5Matches = !string.IsNullOrWhiteSpace(expectedHintMd5) && string.Equals(md5Hex, expectedHintMd5, StringComparison.OrdinalIgnoreCase);
                    var sha1Matches = !string.IsNullOrWhiteSpace(expectedHintSha1) && string.Equals(sha1Hex, expectedHintSha1, StringComparison.OrdinalIgnoreCase);

                    if (crcMatches || md5Matches || sha1Matches)
                    {
                        return (bytes, candidate.FullPath, ext, series, candidate.File.Id, null, false);
                    }
                }

                var label = expectedHintCrc32 ?? expectedHintSha1 ?? expectedHintMd5;
                return (null, null, null, series, null,
                    $"No matching retail base ROM in {series.Title} matched expected base checksum '{label}'.",
                    true);
            }

            if (!string.IsNullOrWhiteSpace(request.BaseGameTitleHint))
            {
                var normalizedHint = NormalizeMatchKey(request.BaseGameTitleHint);
                if (normalizedHint.Length >= 4)
                {
                    var hintMatches = CollectTitleStemMatches(patchableRetailFiles, normalizedHint, format);
                    if (hintMatches.Count == 1)
                    {
                        var uniqueHint = hintMatches[0];
                        return (uniqueHint.Bytes, uniqueHint.FullPath, uniqueHint.Ext, series, uniqueHint.File.Id, null, false);
                    }

                    if (hintMatches.Count > 1)
                    {
                        var distinctStems = hintMatches
                            .Select(m => NormalizeMatchKey(Path.GetFileNameWithoutExtension(m.File.RelativePath)))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();

                        if (distinctStems.Count == 1)
                        {
                            if (preferJapanBase)
                            {
                                var preferredJapan = hintMatches
                                    .Where(m => m.FullPath.Contains("(Japan", StringComparison.OrdinalIgnoreCase))
                                    .ToList();

                                if (preferredJapan.Count == 1)
                                {
                                    var chosen = preferredJapan[0];
                                    return (chosen.Bytes, chosen.FullPath, chosen.Ext, series, chosen.File.Id, null, false);
                                }
                            }

                            var preferredUsa = hintMatches
                                .Where(m => m.FullPath.Contains("(USA", StringComparison.OrdinalIgnoreCase) ||
                                            m.FullPath.Contains("(World)", StringComparison.OrdinalIgnoreCase))
                                .ToList();

                            if (preferredUsa.Count == 1)
                            {
                                var chosen = preferredUsa[0];
                                return (chosen.Bytes, chosen.FullPath, chosen.Ext, series, chosen.File.Id, null, false);
                            }
                        }

                        return (null, null, null, series, null,
                            $"Multiple retail ROMs in {series.Title} matched base ROM '{request.BaseGameTitleHint}'. Select the exact Retail Base ROM manually.",
                            false);
                    }

                    return (null, null, null, series, null,
                        $"No matching retail base ROM for '{request.BaseGameTitleHint}' was found in {series.Title}.",
                        true);
                }
            }

            var normalizedPatchStem = NormalizeMatchKey(Path.GetFileNameWithoutExtension(patchFileName ?? string.Empty));
            var titleMatches = normalizedPatchStem.Length >= 4
                ? CollectTitleStemMatches(patchableRetailFiles, normalizedPatchStem, format)
                : new List<(RomFile File, string FullPath, byte[] Bytes, string Ext)>();

            if (titleMatches.Count == 1)
            {
                var unique = titleMatches[0];
                return (unique.Bytes, unique.FullPath, unique.Ext, series, unique.File.Id, null, false);
            }

            if (titleMatches.Count > 1)
            {
                return (null, null, null, series, null,
                    $"Multiple retail ROMs in {series.Title} could match '{Path.GetFileName(patchFileName)}'. Select the exact Retail Base ROM manually.",
                    false);
            }

            return (null, null, null, series, null,
                $"No matching retail base ROM was found in {series.Title}. Select the exact Retail Base ROM manually.",
                true);
        }

        private static List<(RomFile File, string FullPath, byte[] Bytes, string Ext)> CollectTitleStemMatches(
            List<(RomFile File, string FullPath)> patchableRetailFiles,
            string normalizedTargetStem,
            RomPatchFormat format)
        {
            var matches = new List<(RomFile File, string FullPath, byte[] Bytes, string Ext)>();
            foreach (var candidate in patchableRetailFiles)
            {
                var fileStem = NormalizeMatchKey(Path.GetFileNameWithoutExtension(candidate.File.RelativePath));
                if (fileStem.Length < 4)
                {
                    continue;
                }

                if (normalizedTargetStem.Contains(fileStem, StringComparison.OrdinalIgnoreCase) ||
                    fileStem.Contains(normalizedTargetStem, StringComparison.OrdinalIgnoreCase))
                {
                    var (bytes, ext) = ReadRomBytesAndExtension(candidate.FullPath);
                    if (bytes != null && bytes.Length > 0 &&
                        ValidateBaseRomCompatibility(candidate.FullPath, ext, bytes.LongLength, format, out _))
                    {
                        matches.Add((candidate.File, candidate.FullPath, bytes, ext));
                    }
                }
            }

            return matches;
        }

        private Platform ResolveSeriesByPathPrefix(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || _seriesService == null)
            {
                return null;
            }

            var normalizedFile = Path.GetFullPath(filePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var allSeries = _seriesService.GetAllSeries();
            if (allSeries == null)
            {
                return null;
            }

            return allSeries
                .Where(s => s != null && !string.IsNullOrWhiteSpace(s.Path))
                .Select(s => new
                {
                    Series = s,
                    Root = Path.GetFullPath(s.Path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                })
                .Where(x => normalizedFile.Equals(x.Root, StringComparison.OrdinalIgnoreCase) ||
                            normalizedFile.StartsWith(x.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                            normalizedFile.StartsWith(x.Root + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Root.Length)
                .Select(x => x.Series)
                .FirstOrDefault();
        }
    }
}
