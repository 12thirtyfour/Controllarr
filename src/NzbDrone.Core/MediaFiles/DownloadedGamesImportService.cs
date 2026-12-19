using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Bios;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.MediaFiles.Patching;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Queue;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace NzbDrone.Core.MediaFiles
{
    public interface IDownloadedGamesImportService
    {
        List<ImportResult> ProcessRootFolder(DirectoryInfo directoryInfo);
        List<ImportResult> ProcessPath(string path, ImportMode importMode = ImportMode.Auto, Platform series = null, DownloadClientItem downloadClientItem = null);
        bool ShouldDeleteFolder(DirectoryInfo directoryInfo, Platform series);
    }

    public class DownloadedGamesImportService : IDownloadedGamesImportService
    {
        private const int MaxArchiveExtractionDepth = 5;

        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly Regex SecondaryPartRarRegex = new Regex(
            @"\.part(?!0*1\.rar$)\d+\.rar$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex MultiPartRarRegex = new Regex(
            @"^(?<base>.+?)\.part\d+\.rar$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex LegacyRarPartRegex = new Regex(
            @"\.(?:rar|r\d{2,})$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly IDiskProvider _diskProvider;
        private readonly IDiskScanService _diskScanService;
        private readonly IPlatformService _seriesService;
        private readonly IParsingService _parsingService;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IImportApprovedGames _importApprovedEpisodes;
        private readonly IRuntimeInfo _runtimeInfo;
        private readonly IConfigService _configService;
        private readonly IRejectedFileExtensionService _rejectedFileExtensionService;
        private readonly IRomPatchingService _romPatchingService;
        private readonly IBiosService _biosService;
        private readonly IImportActivityService _importActivityService;
        private readonly IDatCacheService _datCacheService;
        private readonly IGameService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDiscCompressionService _discCompressionService;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly Logger _logger;

        public DownloadedGamesImportService(IDiskProvider diskProvider,
                                               IDiskScanService diskScanService,
                                               IPlatformService seriesService,
                                               IParsingService parsingService,
                                               IMakeImportDecision importDecisionMaker,
                                               IImportApprovedGames importApprovedEpisodes,
                                               IRuntimeInfo runtimeInfo,
                                               IConfigService configService,
                                               IRejectedFileExtensionService rejectedFileExtensionService,
                                               Logger logger,
                                               IRomPatchingService romPatchingService = null,
                                               IBiosService biosService = null,
                                               IImportActivityService importActivityService = null,
                                               IDatCacheService datCacheService = null,
                                               IGameService episodeService = null,
                                               IMediaFileService mediaFileService = null,
                                               IDiscCompressionService discCompressionService = null,
                                               ITrackedDownloadService trackedDownloadService = null)
        {
            _diskProvider = diskProvider;
            _diskScanService = diskScanService;
            _seriesService = seriesService;
            _parsingService = parsingService;
            _importDecisionMaker = importDecisionMaker;
            _importApprovedEpisodes = importApprovedEpisodes;
            _runtimeInfo = runtimeInfo;
            _configService = configService;
            _rejectedFileExtensionService = rejectedFileExtensionService;
            _romPatchingService = romPatchingService;
            _biosService = biosService;
            _importActivityService = importActivityService;
            _datCacheService = datCacheService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _discCompressionService = discCompressionService;
            _trackedDownloadService = trackedDownloadService;
            _logger = logger;
        }

        public List<ImportResult> ProcessRootFolder(DirectoryInfo directoryInfo)
        {
            var results = new List<ImportResult>();

            foreach (var subFolder in _diskProvider.GetDirectories(directoryInfo.FullName))
            {
                var folderResults = ProcessFolder(new DirectoryInfo(subFolder), ImportMode.Auto, null);
                results.AddRange(folderResults);
            }

            foreach (var videoFile in _diskScanService.GetVideoFiles(directoryInfo.FullName, false))
            {
                var fileResults = ProcessFile(new FileInfo(videoFile), ImportMode.Auto, null);
                results.AddRange(fileResults);
            }

            return results;
        }

        public List<ImportResult> ProcessPath(string path, ImportMode importMode = ImportMode.Auto, Platform series = null, DownloadClientItem downloadClientItem = null)
        {
            _logger.Debug("Processing path: {0}", path);

            if (_diskProvider.FolderExists(path))
            {
                var directoryInfo = new DirectoryInfo(path);

                if (series == null)
                {
                    return ProcessFolder(directoryInfo, importMode, downloadClientItem);
                }

                return ProcessFolder(directoryInfo, importMode, series, downloadClientItem);
            }

            if (_diskProvider.FileExists(path))
            {
                var fileInfo = new FileInfo(path);

                if (series == null)
                {
                    return ProcessFile(fileInfo, importMode, downloadClientItem);
                }

                return ProcessFile(fileInfo, importMode, series, downloadClientItem);
            }

            LogInaccessiblePathError(path);
            return new List<ImportResult>();
        }

        public bool ShouldDeleteFolder(DirectoryInfo directoryInfo, Platform series)
        {
            try
            {
                var videoFiles = _diskScanService.GetVideoFiles(directoryInfo.FullName);
                var rarFiles = _diskProvider.GetFiles(directoryInfo.FullName, true).Where(f =>
                    Path.GetExtension(f).Equals(".rar",
                        StringComparison.OrdinalIgnoreCase));

                foreach (var videoFile in videoFiles)
                {
                    var episodeParseResult = Parser.Parser.ParseTitle(Path.GetFileName(videoFile));

                    if (episodeParseResult == null)
                    {
                        var ext = Path.GetExtension(videoFile);
                        var romParseResult = !ext.IsNullOrWhiteSpace() && MediaFileExtensions.Extensions.Contains(ext)
                            ? RomParser.ParseRomName(videoFile)
                            : null;

                        if (romParseResult != null && !string.IsNullOrWhiteSpace(romParseResult.GameTitle))
                        {
                            _logger.Debug("Unimported ROM file detected: [{0}]", videoFile);
                            return false;
                        }

                        _logger.Warn("Unable to parse file on import: [{0}]", videoFile);
                        return false;
                    }

                    _logger.Warn("Unimported ROM file detected: [{0}]", videoFile);
                    return false;
                }

                if (rarFiles.Any(f => _diskProvider.GetFileSize(f) > 10.Megabytes()))
                {
                    _logger.Warn("RAR file detected, will require manual cleanup");
                    return false;
                }

                return true;
            }
            catch (DirectoryNotFoundException e)
            {
                _logger.Debug(e, "Folder {0} has already been removed", directoryInfo.FullName);
                return false;
            }
            catch (Exception e)
            {
                _logger.Debug(e, "Unable to determine whether folder {0} should be removed", directoryInfo.FullName);
                return false;
            }
        }

        private List<ImportResult> ProcessFolder(DirectoryInfo directoryInfo, ImportMode importMode, DownloadClientItem downloadClientItem)
        {
            var cleanedUpName = GetCleanedUpFolderName(directoryInfo.Name);
            var series = _parsingService.GetSeries(cleanedUpName);

            if (series == null)
            {
                _logger.Debug("Unknown Platform {0}", cleanedUpName);

                return new List<ImportResult>
                       {
                           UnknownSeriesResult("Unknown Platform")
                       };
            }

            return ProcessFolder(directoryInfo, importMode, series, downloadClientItem);
        }

        private List<ImportResult> ProcessFolder(DirectoryInfo directoryInfo, ImportMode importMode, Platform series, DownloadClientItem downloadClientItem, int archiveDepth = 0, ParsedGameInfo overrideFolderInfo = null, bool isTemporaryExtractDir = false)
        {
            if (_seriesService.SeriesPathExists(directoryInfo.FullName))
            {
                _logger.Warn("Unable to process folder that is mapped to an existing platform");
                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.PlatformFolder, "Import path is mapped to a platform folder")
                };
            }

            var folderInfo = overrideFolderInfo ?? (isTemporaryExtractDir ? null : Parser.Parser.ParseTitle(directoryInfo.Name));
            var videoFiles = _diskScanService.FilterPaths(directoryInfo.FullName, _diskScanService.GetVideoFiles(directoryInfo.FullName));
            var downloadClientItemInfo = downloadClientItem == null ? null : Parser.Parser.ParseTitle(downloadClientItem.Title);

            if (downloadClientItem == null)
            {
                foreach (var videoFile in videoFiles)
                {
                    if (_diskProvider.IsFileLocked(videoFile))
                    {
                        return new List<ImportResult>
                               {
                                   FileIsLockedResult(videoFile)
                               };
                    }
                }
            }

            if (downloadClientItemInfo is { IsMultiSeason: true })
            {
                _logger.Debug("Download client item is marked as multi-region, not processing automatically to avoid importing incorrect files");

                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.MultiRegion, "Multi-region download, unable to import automatically")
                };
            }

            var patchResults = new List<ImportResult>();
            var handledPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (_biosService != null && series != null)
            {
                try
                {
                    var allCandidateFiles = _diskProvider.GetFiles(directoryInfo.FullName, true);
                    foreach (var candidateFile in allCandidateFiles)
                    {
                        var fileName = Path.GetFileName(candidateFile);
                        if (_biosService.IsKnownBiosFileName(fileName) ||
                            candidateFile.Contains($"{Path.DirectorySeparatorChar}BIOS{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                            candidateFile.Contains($"{Path.DirectorySeparatorChar}bios{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                        {
                            var processed = _biosService.ProcessCandidateBiosFile(candidateFile, series, move: importMode == ImportMode.Move);
                            if (_biosService.IsKnownBiosFileName(fileName))
                            {
                                handledPaths.Add(candidateFile);
                            }

                            if (processed)
                            {
                                _logger.Info("Imported and verified BIOS file {0} from download for {1}", fileName, series.Title);
                                patchResults.Add(new ImportResult(new ImportDecision(new LocalGame
                                {
                                    Path = Path.Combine(series.Path, "BIOS", fileName),
                                    Series = series
                                })));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Error processing candidate BIOS files in download folder {0}", directoryInfo.FullName);
                }
            }

            var remainingVideoFiles = new List<string>();

            foreach (var candidateFile in videoFiles)
            {
                if (handledPaths.Contains(candidateFile))
                {
                    continue;
                }

                if (ArchiveRepackService.IsNonRomArchiveJunkFile(candidateFile))
                {
                    handledPaths.Add(candidateFile);
                    continue;
                }

                var ext = Path.GetExtension(candidateFile);
                if (archiveDepth < MaxArchiveExtractionDepth &&
                    IsSupportedMultiGameArchiveExtension(ext) &&
                    IsMultiGameZipArchive(candidateFile))
                {
                    handledPaths.Add(candidateFile);
                    patchResults.AddRange(ProcessMultiGameZipArchive(new FileInfo(candidateFile), importMode, series, downloadClientItem, archiveDepth));
                    continue;
                }

                if (_romPatchingService != null &&
                    !string.IsNullOrWhiteSpace(ext) &&
                    MediaFileExtensions.PatchExtensions.Contains(ext))
                {
                    var patchOutcome = _romPatchingService.TryApplyPatchFileForSeries(candidateFile, series);
                    if (patchOutcome != null && patchOutcome.Success)
                    {
                        handledPaths.Add(candidateFile);
                        patchResults.Add(new ImportResult(new ImportDecision(new LocalGame
                        {
                            Path = patchOutcome.OutputRomPath ?? candidateFile,
                            Series = series
                        })));
                        continue;
                    }
                }

                remainingVideoFiles.Add(candidateFile);
            }

            _importActivityService?.SetCurrentActivity("Verifying Hash...");
            var decisions = _importDecisionMaker.GetImportDecisions(remainingVideoFiles, series, downloadClientItem, downloadClientItemInfo, folderInfo, true);
            if (decisions != null && decisions.Count > 0)
            {
                foreach (var decision in decisions)
                {
                    var decisionFile = decision?.LocalEpisode?.Path;
                    if (!string.IsNullOrWhiteSpace(decisionFile))
                    {
                        handledPaths.Add(decisionFile);
                    }
                }
            }

            var nestedArchiveDecisionsToExtract = new List<ImportDecision>();
            var directOrSingleDecisions = decisions;

            if (decisions != null && decisions.Count > 0 && archiveDepth < MaxArchiveExtractionDepth)
            {
                directOrSingleDecisions = new List<ImportDecision>(decisions.Count);
                foreach (var decision in decisions)
                {
                    if (ShouldExtractRejectedArchive(decision))
                    {
                        nestedArchiveDecisionsToExtract.Add(decision);
                    }
                    else
                    {
                        directOrSingleDecisions.Add(decision);
                    }
                }
            }

            var importResults = ImportDecisionsWithArchiveExtraction(directOrSingleDecisions, importMode, series, downloadClientItem) ?? new List<ImportResult>();

            foreach (var rejectedArchiveDecision in nestedArchiveDecisionsToExtract)
            {
                var nestedResults = ProcessExtractedArchiveFile(
                    new FileInfo(rejectedArchiveDecision.LocalEpisode.Path),
                    importMode,
                    series,
                    downloadClientItem,
                    folderInfo,
                    archiveDepth);

                if (nestedResults != null && nestedResults.Count > 0)
                {
                    importResults.AddRange(nestedResults);
                }
                else
                {
                    importResults.AddRange(ImportDecisionsWithArchiveExtraction(new List<ImportDecision> { rejectedArchiveDecision }, importMode, series, downloadClientItem) ?? new List<ImportResult>());
                }
            }

            importResults.AddRange(patchResults);

            if (archiveDepth < MaxArchiveExtractionDepth)
            {
                var unhandledArchives = GetUnhandledArchiveFiles(directoryInfo.FullName, handledPaths, series?.TitleSlug);
                foreach (var archivePath in unhandledArchives)
                {
                    importResults.AddRange(ProcessExtractedArchiveFile(
                        new FileInfo(archivePath),
                        importMode,
                        series,
                        downloadClientItem,
                        folderInfo,
                        archiveDepth));
                }
            }

            if (importMode == ImportMode.Auto)
            {
                importMode = (downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy;
            }

            if (importMode == ImportMode.Move &&
                importResults.Any(i => i.Result == ImportResultType.Imported))
            {
                DeleteEmptySubdirectories(directoryInfo.FullName);

                var isFolderEmpty = _diskProvider.FolderExists(directoryInfo.FullName) &&
                                    !_diskScanService.GetVideoFiles(directoryInfo.FullName).Any() &&
                                    !_diskProvider.GetFiles(directoryInfo.FullName, true).Any();

                if (isFolderEmpty || ShouldDeleteFolder(directoryInfo, series))
                {
                    _logger.Debug("Deleting folder after importing valid files");

                    try
                    {
                        _diskProvider.DeleteFolder(directoryInfo.FullName, true);
                    }
                    catch (IOException e)
                    {
                        _logger.Debug(e, "Unable to delete folder after importing: {0}", e.Message);
                    }
                }
            }
            else if (importResults.Empty())
            {
                importResults.AddIfNotNull(CheckEmptyResultForIssue(directoryInfo.FullName));
            }

            return importResults;
        }

        private List<ImportResult> ProcessFile(FileInfo fileInfo, ImportMode importMode, DownloadClientItem downloadClientItem)
        {
            var series = _parsingService.GetSeries(Path.GetFileNameWithoutExtension(fileInfo.Name));

            if (series == null)
            {
                _logger.Debug("Unknown Platform for file: {0}", fileInfo.Name);

                return new List<ImportResult>
                       {
                           UnknownSeriesResult(string.Format("Unknown Platform for file: {0}", fileInfo.Name), fileInfo.FullName)
                       };
            }

            return ProcessFile(fileInfo, importMode, series, downloadClientItem);
        }

        private List<ImportResult> ProcessFile(FileInfo fileInfo, ImportMode importMode, Platform series, DownloadClientItem downloadClientItem, int archiveDepth = 0)
        {
            if (Path.GetFileNameWithoutExtension(fileInfo.Name).StartsWith("._"))
            {
                _logger.Debug("[{0}] starts with '._', skipping", fileInfo.FullName);

                return new List<ImportResult>
                       {
                           new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName }, new ImportRejection(ImportRejectionReason.InvalidFilePath, "Invalid ROM file, filename starts with '._'")), "Invalid ROM file, filename starts with '._'")
                       };
            }

            var extension = Path.GetExtension(fileInfo.Name);

            if (FileExtensions.DangerousExtensions.Contains(extension))
            {
                return new List<ImportResult>
                {
                    new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName },
                            new ImportRejection(ImportRejectionReason.DangerousFile, $"Caution: Found potentially dangerous file with extension: {extension}")),
                        $"Caution: Found potentially dangerous file with extension: {extension}")
                };
            }

            if (FileExtensions.ExecutableExtensions.Contains(extension))
            {
                return new List<ImportResult>
                {
                    new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName },
                            new ImportRejection(ImportRejectionReason.ExecutableFile, $"Caution: Found executable file with extension: '{extension}'")),
                        $"Caution: Found executable file with extension: '{extension}'")
                };
            }

            if (FileExtensions.ParseUserRejectedExtensions(_configService.UserRejectedExtensions).Contains(extension))
            {
                return new List<ImportResult>
                {
                    new ImportResult(new ImportDecision(new LocalGame
                            {
                                Path = fileInfo.FullName
                            },
                            new ImportRejection(ImportRejectionReason.UserRejectedExtension, $"Caution: Found file with user defined rejected extension: '{extension}'")),
                        $"Caution: Found executable file with user defined rejected extension: '{extension}'")
                };
            }

            if (_biosService != null && series != null && (_biosService.IsKnownBiosFileName(fileInfo.Name) || RegionHelper.IsBios(fileInfo.Name)))
            {
                var processed = _biosService.ProcessCandidateBiosFile(fileInfo.FullName, series, move: importMode == ImportMode.Move);
                if (processed)
                {
                    _logger.Info("Imported and verified downloaded BIOS file {0} for {1}", fileInfo.Name, series.Title);
                    return new List<ImportResult>
                    {
                        new ImportResult(new ImportDecision(new LocalGame
                        {
                            Path = Path.Combine(series.Path, "BIOS", fileInfo.Name),
                            Series = series
                        }))
                    };
                }
            }

            if (extension.IsNullOrWhiteSpace() || !MediaFileExtensions.Extensions.Contains(extension))
            {
                if (archiveDepth < MaxArchiveExtractionDepth &&
                    IsExtractableArchiveFile(fileInfo.FullName) &&
                    !ArchiveRepackService.IsNonRomArchiveJunkFile(fileInfo.FullName) &&
                    File.Exists(fileInfo.FullName))
                {
                    return ProcessExtractedArchiveFile(fileInfo, importMode, series, downloadClientItem, null, archiveDepth);
                }

                var crossMatch = TryHandleNoWastedDownload(fileInfo, series, importMode, downloadClientItem, null);
                if (crossMatch != null)
                {
                    return crossMatch;
                }

                _logger.Debug("[{0}] has an unsupported extension: '{1}'", fileInfo.FullName, extension);

                return new List<ImportResult>
                       {
                           new ImportResult(new ImportDecision(new LocalGame { Path = fileInfo.FullName },
                               new ImportRejection(ImportRejectionReason.UnsupportedExtension, $"Invalid ROM file, unsupported extension: '{extension}'")),
                               $"Invalid ROM file, unsupported extension: '{extension}'")
                       };
            }

            if (downloadClientItem == null)
            {
                if (_diskProvider.IsFileLocked(fileInfo.FullName))
                {
                    return new List<ImportResult>
                           {
                               FileIsLockedResult(fileInfo.FullName)
                           };
                }
            }

            if (_romPatchingService != null && MediaFileExtensions.PatchExtensions.Contains(extension))
            {
                var patchOutcome = _romPatchingService.TryApplyPatchFileForSeries(fileInfo.FullName, series);
                if (patchOutcome != null && patchOutcome.Success)
                {
                    var patchedEpisode = new LocalGame
                    {
                        Path = patchOutcome.OutputRomPath ?? fileInfo.FullName,
                        Series = series
                    };

                    return new List<ImportResult>
                    {
                        new ImportResult(new ImportDecision(patchedEpisode))
                    };
                }
            }

            if (archiveDepth < MaxArchiveExtractionDepth &&
                IsSupportedMultiGameArchiveExtension(extension) &&
                IsMultiGameZipArchive(fileInfo.FullName))
            {
                return ProcessMultiGameZipArchive(fileInfo, importMode, series, downloadClientItem, archiveDepth);
            }

            var downloadClientItemInfo = downloadClientItem == null ? null : Parser.Parser.ParseTitle(downloadClientItem.Title);
            var decisions = _importDecisionMaker.GetImportDecisions(new List<string>() { fileInfo.FullName }, series, downloadClientItem, downloadClientItemInfo, null, true);

            if (decisions != null && decisions.Any() && decisions.All(d => !d.Approved))
            {
                if (archiveDepth < MaxArchiveExtractionDepth &&
                    decisions.All(ShouldExtractRejectedArchive))
                {
                    var nestedResults = ProcessExtractedArchiveFile(fileInfo, importMode, series, downloadClientItem, null, archiveDepth);
                    if (nestedResults != null && nestedResults.Count > 0)
                    {
                        return nestedResults;
                    }
                }

                if (decisions.All(d => d?.Rejections?.Any(r => r.Reason == ImportRejectionReason.UnverifiedRomHash) == true))
                {
                    var convertedDiscResults = TryConvertAndVerifyDiscFile(fileInfo, series, importMode, downloadClientItem, downloadClientItemInfo);
                    if (convertedDiscResults != null && convertedDiscResults.Count > 0)
                    {
                        return convertedDiscResults;
                    }
                }

                var firstDecision = decisions.First();
                var crossMatch = TryHandleNoWastedDownload(fileInfo, series, importMode, downloadClientItem, firstDecision.LocalEpisode);
                if (crossMatch != null)
                {
                    return crossMatch;
                }
            }

            return ImportDecisionsWithArchiveExtraction(decisions, importMode, series, downloadClientItem);
        }

        private List<ImportResult> ImportDecisionsWithArchiveExtraction(
            List<ImportDecision> decisions,
            ImportMode importMode,
            Platform series,
            DownloadClientItem downloadClientItem)
        {
            if (decisions == null || decisions.Count == 0)
            {
                return _importApprovedEpisodes.Import(decisions, true, downloadClientItem, importMode) ?? new List<ImportResult>();
            }

            var archiveDecisionsToExtract = new List<ImportDecision>();
            var directDecisions = new List<ImportDecision>();

            foreach (var decision in decisions)
            {
                if (decision != null &&
                    decision.Approved &&
                    decision.LocalEpisode != null &&
                    ShouldExtractSingleGameArchiveForImport(decision.LocalEpisode.Path, decision.LocalEpisode.Series ?? series))
                {
                    archiveDecisionsToExtract.Add(decision);
                }
                else
                {
                    directDecisions.Add(decision);
                }
            }

            if (archiveDecisionsToExtract.Count == 0)
            {
                return _importApprovedEpisodes.Import(decisions, true, downloadClientItem, importMode);
            }

            var allResults = new List<ImportResult>();

            if (directDecisions.Count > 0)
            {
                allResults.AddRange(_importApprovedEpisodes.Import(directDecisions, true, downloadClientItem, importMode));
            }

            var effectiveImportMode = importMode == ImportMode.Auto
                ? ((downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy)
                : importMode;

            foreach (var archiveDecision in archiveDecisionsToExtract)
            {
                allResults.AddRange(ImportExtractedSingleGameArchive(
                    archiveDecision,
                    effectiveImportMode,
                    archiveDecision.LocalEpisode.Series ?? series,
                    downloadClientItem));
            }

            return allResults;
        }

        private static bool ShouldExtractSingleGameArchiveForImport(string archivePath, Platform series)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return false;
            }

            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;
            if (!ArchiveRepackService.IsArchiveExtension(ext) ||
                ArchiveRepackService.IsSplitChipRomZip(archivePath, series?.TitleSlug))
            {
                return false;
            }

            var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(series);
            return RomFileMovingService.ShouldUnwrapArchiveBeforeMove(archivePath, ext, shouldCompress, series);
        }

        private List<ImportResult> ImportExtractedSingleGameArchive(
            ImportDecision archiveDecision,
            ImportMode effectiveImportMode,
            Platform targetSeries,
            DownloadClientItem downloadClientItem)
        {
            var archivePath = archiveDecision.LocalEpisode.Path;
            var baseDir = Path.GetDirectoryName(archivePath);
            var folderPrefix = Path.GetFileNameWithoutExtension(archivePath) + "_extract_" + Guid.NewGuid().ToString("N")[..8];
            var extractDir = !string.IsNullOrWhiteSpace(baseDir)
                ? Path.Combine(baseDir, folderPrefix)
                : Path.Combine(Path.GetTempPath(), folderPrefix);

            try
            {
                _importActivityService?.SetCurrentActivity("Extracting...");
                _logger.Info("Extracting verified single-game archive {0} to {1}", archivePath, extractDir);

                try
                {
                    Directory.CreateDirectory(extractDir);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    _logger.Trace(ex, "Unable to prepare single-game extract directory {0}", extractDir);
                    extractDir = Path.Combine(Path.GetTempPath(), folderPrefix);
                    Directory.CreateDirectory(extractDir);
                }

                var rejectedExtensions = FileExtensions.ParseUserRejectedExtensions(_configService?.UserRejectedExtensions ?? string.Empty);
                var extractedFiles = new List<string>();
                ExtractArchiveEntriesForSingleGame(archivePath, extractDir, 0, 5, rejectedExtensions, extractedFiles);

                var biosFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var extractedFile in extractedFiles)
                {
                    var fileName = Path.GetFileName(extractedFile);
                    var isBios = (targetSeries != null && _biosService != null && _biosService.IsKnownBiosFileName(fileName)) ||
                                 RegionHelper.IsBios(fileName, null, null, extractedFile);
                    if (isBios)
                    {
                        biosFiles.Add(extractedFile);
                        if (_biosService != null && targetSeries != null)
                        {
                            _biosService.ProcessCandidateBiosFile(extractedFile, targetSeries, move: effectiveImportMode == ImportMode.Move);
                        }
                    }
                }

                var romCandidates = extractedFiles
                    .Where(f => !biosFiles.Contains(f))
                    .Where(f =>
                    {
                        var ext = Path.GetExtension(f);
                        return MediaFileExtensions.RomExtensions.Contains(ext) ||
                               DiscSheetHelper.IsCompanionTrackExtension(ext);
                    })
                    .ToList();

                var primaryRomPath = ArchiveRepackService.ResolvePrimaryRomFile(romCandidates);
                if (string.IsNullOrWhiteSpace(primaryRomPath) || !File.Exists(primaryRomPath))
                {
                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                archiveDecision.LocalEpisode,
                                new ImportRejection(ImportRejectionReason.ArchiveFile, "Extracted archive did not contain a valid single-game ROM set")),
                            "Extracted archive did not contain a valid single-game ROM set")
                    };
                }

                if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(primaryRomPath)))
                {
                    DiscSheetHelper.RepairSheetInPlaceIfNeeded(primaryRomPath);
                }

                var primaryDir = Path.GetDirectoryName(primaryRomPath);
                if (_configService != null &&
                    _configService.ImportExtraFiles &&
                    !string.IsNullOrWhiteSpace(primaryDir))
                {
                    foreach (var extractedFile in extractedFiles)
                    {
                        if (biosFiles.Contains(extractedFile))
                        {
                            continue;
                        }

                        var ext = Path.GetExtension(extractedFile);
                        if (MediaFileExtensions.RomExtensions.Contains(ext) ||
                            DiscSheetHelper.IsCompanionTrackExtension(ext) ||
                            !File.Exists(extractedFile))
                        {
                            continue;
                        }

                        var fileDir = Path.GetDirectoryName(extractedFile);
                        if (!string.Equals(fileDir, primaryDir, StringComparison.OrdinalIgnoreCase))
                        {
                            var adjacentPath = Path.Combine(primaryDir, Path.GetFileName(extractedFile));
                            if (!File.Exists(adjacentPath))
                            {
                                File.Copy(extractedFile, adjacentPath, overwrite: false);
                            }
                        }
                    }
                }

                var orig = archiveDecision.LocalEpisode;
                var extractedLocalEpisode = new LocalGame
                {
                    Path = primaryRomPath,
                    Size = DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(primaryRomPath))
                        ? DiscSheetHelper.GetEffectiveFileSize(primaryRomPath)
                        : new FileInfo(primaryRomPath).Length,
                    FileEpisodeInfo = orig.FileEpisodeInfo,
                    DownloadClientEpisodeInfo = orig.DownloadClientEpisodeInfo,
                    DownloadItem = orig.DownloadItem,
                    FolderEpisodeInfo = orig.FolderEpisodeInfo ?? new ParsedGameInfo { ReleaseTitle = Path.GetFileNameWithoutExtension(archivePath) },
                    Series = targetSeries,
                    Episodes = orig.Episodes,
                    Quality = orig.Quality,
                    Languages = orig.Languages,
                    IndexerFlags = orig.IndexerFlags,
                    ReleaseType = orig.ReleaseType,
                    ExistingFile = false,
                    SceneSource = orig.SceneSource,
                    ReleaseGroup = orig.ReleaseGroup,
                    ReleaseHash = orig.ReleaseHash,
                    SceneName = !string.IsNullOrWhiteSpace(orig.SceneName) ? orig.SceneName : Path.GetFileNameWithoutExtension(primaryRomPath),
                    OtherVideoFiles = false,
                    Release = orig.Release,
                    ShouldImportExtras = orig.ShouldImportExtras,
                    PossibleExtraFiles = orig.PossibleExtraFiles,
                    RomHashVerified = orig.RomHashVerified,
                    RomHashes = orig.RomHashes
                };

                var extractedResults = _importApprovedEpisodes.Import(
                    new List<ImportDecision> { new ImportDecision(extractedLocalEpisode) },
                    true,
                    downloadClientItem,
                    effectiveImportMode);

                if (effectiveImportMode == ImportMode.Move &&
                    extractedResults.Any(r => r.Result == ImportResultType.Imported) &&
                    !extractedResults.Any(r => r.Result == ImportResultType.Rejected))
                {
                    if (_diskProvider.FileExists(archivePath))
                    {
                        _diskProvider.DeleteFile(archivePath);
                    }
                    else if (File.Exists(archivePath))
                    {
                        File.Delete(archivePath);
                    }
                }

                return extractedResults;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to extract verified single-game archive {0}", archivePath);
                return new List<ImportResult>
                {
                    new ImportResult(
                        new ImportDecision(
                            archiveDecision.LocalEpisode,
                            new ImportRejection(ImportRejectionReason.ArchiveFile, $"Failed to extract archive: {ex.Message}")),
                        $"Failed to extract archive: {ex.Message}")
                };
            }
            finally
            {
                if (Directory.Exists(extractDir))
                {
                    try
                    {
                        Directory.Delete(extractDir, true);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to clean up temporary extraction folder {0}", extractDir);
                    }
                }
            }
        }

        private static void ExtractArchiveEntriesForSingleGame(
            string archivePath,
            string targetDir,
            int depth,
            int maxDepth,
            HashSet<string> rejectedExtensions,
            List<string> collectedFiles)
        {
            if (depth > maxDepth || !File.Exists(archivePath))
            {
                return;
            }

            Directory.CreateDirectory(targetDir);
            var targetDirFull = Path.GetFullPath(targetDir);
            if (!targetDirFull.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                targetDirFull += Path.DirectorySeparatorChar;
            }

            var ext = Path.GetExtension(archivePath);
            var newlyExtracted = new List<string>();
            var newlyExtractedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (ArchiveRepackService.IsArchiveExtension(ext))
            {
                ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
                {
                    var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryName = Path.GetFileName(entryKey);
                    if (ArchiveRepackService.IsJunkEntry(entryKey, entryName))
                    {
                        return;
                    }

                    var entryExt = Path.GetExtension(entryName);
                    if (ShouldSkipExtractedExtension(entryExt, rejectedExtensions))
                    {
                        return;
                    }

                    var destPath = ArchiveRepackService.ToSafeExtractPath(targetDirFull, entryKey, preserveRelativePaths: true);
                    if (string.IsNullOrWhiteSpace(destPath))
                    {
                        return;
                    }

                    var destParent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                    {
                        Directory.CreateDirectory(destParent);
                    }

                    using (var entryStream = openStream())
                    using (var outputStream = File.Create(destPath))
                    {
                        entryStream.CopyTo(outputStream);
                    }

                    if (newlyExtractedSet.Add(destPath))
                    {
                        newlyExtracted.Add(destPath);
                    }
                });
            }

            foreach (var extractedPath in newlyExtracted)
            {
                if (IsExtractableArchiveFile(extractedPath))
                {
                    if (depth < maxDepth)
                    {
                        var nestedDir = Path.Combine(Path.GetDirectoryName(extractedPath) ?? targetDir, "nested_" + Guid.NewGuid().ToString("N")[..8]);
                        ExtractArchiveEntriesForSingleGame(extractedPath, nestedDir, depth + 1, maxDepth, rejectedExtensions, collectedFiles);
                    }

                    try
                    {
                        if (File.Exists(extractedPath))
                        {
                            File.Delete(extractedPath);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        StaticLogger.Trace(ex, "Unable to remove partial extracted file {0}", extractedPath);
                    }
                }
                else
                {
                    collectedFiles.Add(extractedPath);
                }
            }
        }

        private static bool ShouldSkipExtractedExtension(string ext, HashSet<string> rejectedExtensions)
        {
            if (string.IsNullOrWhiteSpace(ext))
            {
                return false;
            }

            return FileExtensions.DangerousExtensions.Contains(ext) ||
                   FileExtensions.ExecutableExtensions.Contains(ext) ||
                   (rejectedExtensions != null && rejectedExtensions.Contains(ext));
        }

        private List<ImportResult> TryHandleNoWastedDownload(FileInfo fileInfo, Platform targetSeries, ImportMode importMode, DownloadClientItem downloadClientItem, LocalGame existingLocalEpisode)
        {
            if ((_datCacheService == null && _mediaFileService == null) || fileInfo == null || !fileInfo.Exists || downloadClientItem == null)
            {
                return null;
            }

            try
            {
                var hashes = existingLocalEpisode?.RomHashes != null && existingLocalEpisode.RomHashes.Count > 0
                    ? existingLocalEpisode.RomHashes
                    : UnmanagedDiskScanner.ComputeFileOrArchiveHashes(fileInfo.FullName, MediaFileExtensions.RomExtensions, _datCacheService, _logger, _discCompressionService);

                hashes.TryGetValue("CRC32", out var crc32);
                hashes.TryGetValue("SHA-1", out var sha1);
                hashes.TryGetValue("MD5", out var md5);
                hashes.TryGetValue("SHA-256", out var sha256);
                hashes.TryGetValue("CHD-SHA1", out var chdSha1);

                var duplicateLibraryFile = TryFindMatchingLibraryFile(fileInfo, hashes);
                if (duplicateLibraryFile != null)
                {
                    var duplicateMessage = $"File '{fileInfo.Name}' failed verification and its hash matches already-imported library file '{duplicateLibraryFile.RelativePath ?? duplicateLibraryFile.Path}'. Failing and blocklisting download.";
                    _logger.Info(duplicateMessage);

                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = fileInfo.FullName, RomHashes = hashes },
                                new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, duplicateMessage)),
                            duplicateMessage)
                    };
                }

                if (_datCacheService == null)
                {
                    return null;
                }

                var matchedWithPlatform = _datCacheService.FindPlatformByHash(crc32, sha1, md5, sha256) ??
                                          (!string.IsNullOrWhiteSpace(chdSha1) ? _datCacheService.FindPlatformByChdSha1(chdSha1) : null);
                var matchedEntry = matchedWithPlatform?.DatEntry;
                if (matchedEntry == null)
                {
                    return null;
                }

                var rawPlatformSlug = matchedWithPlatform.PlatformSlug ?? matchedWithPlatform.DatFile?.Name;
                var matchedPlatformSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(rawPlatformSlug, matchedWithPlatform.DatFile?.Name);
                var allPlatforms = _seriesService.GetAllSeries();
                var matchedPlatform = allPlatforms.FirstOrDefault(s =>
                    string.Equals(PlatformCompatibilityValidator.NormalizePlatformSlug(s.TitleSlug, s.Title), matchedPlatformSlug, StringComparison.OrdinalIgnoreCase));

                Game matchedEpisode = null;
                if (matchedPlatform != null && _episodeService != null)
                {
                    var games = _episodeService.GetEpisodeBySeries(matchedPlatform.Id);
                    var normalizedTargetName = CleanTitleForMatch(matchedEntry.GameName ?? matchedEntry.RomName);
                    matchedEpisode = games.FirstOrDefault(g =>
                        string.Equals(CleanTitleForMatch(g.Title), normalizedTargetName, StringComparison.OrdinalIgnoreCase));
                }

                if (matchedPlatform != null && matchedEpisode != null && matchedEpisode.HasFile)
                {
                    var alreadyHaveMessage = $"Matches '{matchedEpisode.Title}' ({matchedPlatform.Title}), which is already imported in your library; failing and blocklisting download.";
                    _logger.Info("No Wasted Downloads: File '{0}' {1}", fileInfo.Name, alreadyHaveMessage);

                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = fileInfo.FullName },
                                new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, alreadyHaveMessage)),
                            alreadyHaveMessage)
                    };
                }

                if (matchedPlatform != null && matchedEpisode != null && matchedPlatform.Monitored && matchedEpisode.Monitored)
                {
                    _logger.Info(
                        "No Wasted Downloads: File '{0}' matched monitored ROM '{1}' on platform '{2}'. Importing for matched ROM and failing original request.",
                        fileInfo.Name,
                        matchedEpisode.Title,
                        matchedPlatform.Title);

                    var matchedLocalEpisode = new LocalGame
                    {
                        Path = fileInfo.FullName,
                        Size = fileInfo.Length,
                        Series = matchedPlatform,
                        Episodes = new List<Game> { matchedEpisode },
                        RomHashes = hashes,
                        RomHashVerified = true
                    };

                    var importResults = ImportDecisionsWithArchiveExtraction(
                        new List<ImportDecision> { new ImportDecision(matchedLocalEpisode) },
                        importMode,
                        matchedPlatform,
                        downloadClientItem);
                    if (importResults.Any(r => r.Result == ImportResultType.Imported))
                    {
                        CancelPendingDownloadsForImportedGame(matchedEpisode.Id, downloadClientItem?.DownloadId);

                        var crossMessage = $"Imported as '{matchedEpisode.Title}' ({matchedPlatform.Title}); failing original request so search continues.";
                        return new List<ImportResult>
                        {
                            new ImportResult(
                                new ImportDecision(
                                    new LocalGame { Path = fileInfo.FullName },
                                    new ImportRejection(ImportRejectionReason.CrossPlatformMatchImported, crossMessage)),
                                crossMessage)
                        };
                    }
                }

                // Issue #12: ONLY hold for manual intervention if it matches a game IN our libraries that is NOT monitored.
                // If the matched platform or game is not in our configured library at all, fail and blocklist it.
                if (matchedPlatform == null || matchedEpisode == null)
                {
                    var unownedMessage = $"File '{fileInfo.Name}' does not match any game in your configured libraries; failing and blocklisting download.";
                    _logger.Info("No Wasted Downloads: {0}", unownedMessage);

                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = fileInfo.FullName, RomHashes = hashes },
                                new ImportRejection(ImportRejectionReason.UnverifiedRomHash, unownedMessage)),
                            unownedMessage)
                    };
                }

                var matchedLabel = matchedEpisode.Title ?? matchedEntry.GameName ?? matchedEntry.RomName ?? fileInfo.Name;
                var platformLabel = matchedPlatform.Title ?? matchedWithPlatform.DatFile?.Name ?? matchedWithPlatform.PlatformSlug ?? "Unknown Platform";
                var isSamePlatform = targetSeries != null &&
                    (matchedPlatform.Id == targetSeries.Id ||
                     string.Equals(
                         PlatformCompatibilityValidator.NormalizePlatformSlug(targetSeries.TitleSlug, targetSeries.Title),
                         matchedPlatformSlug,
                         StringComparison.OrdinalIgnoreCase));

                var holdMessage = isSamePlatform
                    ? $"Held for review (unmonitored ROM): '{matchedLabel}' on '{targetSeries.Title}' is a valid DAT-verified ROM, but this version is unmonitored in your library. Use Manual Import to keep it, or remove from queue to discard."
                    : $"Held for review (different platform / unmonitored): Downloaded for '{targetSeries?.Title}', but file is a valid DAT-verified ROM for unmonitored game '{matchedLabel}' ({platformLabel}). Use Manual Import to keep it, or remove from queue to discard.";

                _logger.Warn("No Wasted Downloads: {0}", holdMessage);

                return new List<ImportResult>
                {
                    new ImportResult(
                        new ImportDecision(
                            new LocalGame { Path = fileInfo.FullName },
                            new ImportRejection(ImportRejectionReason.UnmonitoredDatMatch, holdMessage)),
                        holdMessage)
                };
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to cross-match rejected file '{0}' in DAT cache.", fileInfo.FullName);
                return null;
            }
        }

        private void CancelPendingDownloadsForImportedGame(int importedGameId, string currentDownloadId)
        {
            if (_trackedDownloadService == null || importedGameId <= 0)
            {
                return;
            }

            try
            {
                var pending = _trackedDownloadService.GetTrackedDownloads()
                    .Where(t =>
                        t?.DownloadItem != null &&
                        !string.Equals(t.DownloadItem.DownloadId, currentDownloadId, StringComparison.OrdinalIgnoreCase) &&
                        t.State != TrackedDownloadState.Imported &&
                        t.State != TrackedDownloadState.Failed &&
                        t.RemoteEpisode?.Episodes != null &&
                        t.RemoteEpisode.Episodes.Count == 1 &&
                        t.RemoteEpisode.Episodes[0].Id == importedGameId)
                    .ToList();

                foreach (var other in pending)
                {
                    _logger.Info(
                        "Cancelling redundant download '{0}' because game ID {1} was just imported via cross-match.",
                        other.DownloadItem.Title,
                        importedGameId);
                    other.Fail();
                    _trackedDownloadService.StopTracking(other.DownloadItem.DownloadId);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to cancel redundant downloads for imported game ID {0}", importedGameId);
            }
        }

        private List<ImportResult> TryConvertAndVerifyDiscFile(
            FileInfo fileInfo,
            Platform series,
            ImportMode importMode,
            DownloadClientItem downloadClientItem,
            ParsedGameInfo downloadClientItemInfo)
        {
            if (_discCompressionService == null || fileInfo == null || !fileInfo.Exists)
            {
                return null;
            }

            var ext = fileInfo.Extension?.ToLowerInvariant();
            if (ext is not (".rvz" or ".chd"))
            {
                return null;
            }

            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-disc-verify-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                _importActivityService?.SetCurrentActivity($"Converting {fileInfo.Name} for hash verification...");

                if (!_discCompressionService.DecompressDisc(
                        fileInfo.FullName,
                        tempDir,
                        out var primaryOutputPath,
                        Path.GetFileNameWithoutExtension(fileInfo.Name),
                        series?.TitleSlug) ||
                    string.IsNullOrWhiteSpace(primaryOutputPath) ||
                    !File.Exists(primaryOutputPath))
                {
                    return null;
                }

                var convertedDecisions = _importDecisionMaker.GetImportDecisions(
                    new List<string> { primaryOutputPath },
                    series,
                    downloadClientItem,
                    downloadClientItemInfo,
                    null,
                    true);

                if (convertedDecisions == null || !convertedDecisions.Any(d => d.Approved))
                {
                    return null;
                }

                _logger.Info(
                    "Verified disc download '{0}' after converting from {1} to {2}.",
                    fileInfo.Name,
                    ext,
                    Path.GetExtension(primaryOutputPath));

                var effectiveMode = importMode == ImportMode.Copy ? ImportMode.Copy : ImportMode.Move;
                var results = _importApprovedEpisodes.Import(convertedDecisions, true, downloadClientItem, effectiveMode);

                if (results != null &&
                    results.Any(r => r.Result == ImportResultType.Imported) &&
                    importMode != ImportMode.Copy &&
                    (downloadClientItem == null || downloadClientItem.CanMoveFiles) &&
                    File.Exists(fileInfo.FullName))
                {
                    try
                    {
                        _diskProvider.DeleteFile(fileInfo.FullName);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to delete converted source disc '{0}' after import", fileInfo.FullName);
                    }
                }

                return results;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to convert and verify disc file '{0}'", fileInfo.FullName);
                return null;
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
                        _logger.Trace(ex, "Unable to clean up disc verification temp directory '{0}'", tempDir);
                    }
                }
            }
        }

        private RomFile TryFindMatchingLibraryFile(FileInfo fileInfo, Dictionary<string, string> hashes)
        {
            if (_mediaFileService == null || hashes == null || hashes.Count == 0)
            {
                return null;
            }

            var allPlatforms = _seriesService?.GetAllSeries();
            if (allPlatforms == null || allPlatforms.Count == 0)
            {
                return null;
            }

            var platformIds = allPlatforms.Select(s => s.Id).ToList();
            var libraryFiles = _mediaFileService.GetFilesBySeriesIds(platformIds);
            if (libraryFiles == null || libraryFiles.Count == 0)
            {
                return null;
            }

            var platformById = allPlatforms.ToDictionary(s => s.Id);
            hashes.TryGetValue("CRC32", out var crc32);
            hashes.TryGetValue("SHA-1", out var sha1);
            hashes.TryGetValue("MD5", out var md5);
            hashes.TryGetValue("SHA-256", out var sha256);
            hashes.TryGetValue("CHD-SHA1", out var chdSha1);

            foreach (var libraryFile in libraryFiles)
            {
                if (!string.IsNullOrWhiteSpace(libraryFile.ReleaseHash) &&
                    (string.Equals(libraryFile.ReleaseHash, crc32, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(libraryFile.ReleaseHash, sha1, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(libraryFile.ReleaseHash, md5, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(libraryFile.ReleaseHash, sha256, StringComparison.OrdinalIgnoreCase)))
                {
                    return libraryFile;
                }

                if (!string.IsNullOrWhiteSpace(libraryFile.ChdHash) &&
                    !string.IsNullOrWhiteSpace(chdSha1) &&
                    string.Equals(libraryFile.ChdHash, chdSha1, StringComparison.OrdinalIgnoreCase))
                {
                    return libraryFile;
                }

                var hasComparableReleaseHash = !string.IsNullOrWhiteSpace(libraryFile.ReleaseHash) &&
                                               (!string.IsNullOrWhiteSpace(crc32) ||
                                                !string.IsNullOrWhiteSpace(sha1) ||
                                                !string.IsNullOrWhiteSpace(md5) ||
                                                !string.IsNullOrWhiteSpace(sha256));
                var hasComparableChdHash = !string.IsNullOrWhiteSpace(libraryFile.ChdHash) &&
                                           !string.IsNullOrWhiteSpace(chdSha1);

                if (hasComparableReleaseHash || hasComparableChdHash)
                {
                    continue;
                }

                if (libraryFile.Size != fileInfo.Length)
                {
                    continue;
                }

                platformById.TryGetValue(libraryFile.PlatformId, out var platform);
                var candidatePath = !string.IsNullOrWhiteSpace(libraryFile.Path) && Path.IsPathRooted(libraryFile.Path)
                    ? libraryFile.Path
                    : (platform != null && !string.IsNullOrWhiteSpace(platform.Path) && !string.IsNullOrWhiteSpace(libraryFile.RelativePath)
                        ? Path.Combine(platform.Path, libraryFile.RelativePath)
                        : null);

                if (string.IsNullOrWhiteSpace(candidatePath) || !_diskProvider.FileExists(candidatePath))
                {
                    continue;
                }

                var candidateHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(candidatePath, MediaFileExtensions.RomExtensions, _datCacheService, _logger, _discCompressionService);

                var updatedHash = false;
                if (string.IsNullOrWhiteSpace(libraryFile.ReleaseHash))
                {
                    if (candidateHashes.TryGetValue("SHA-1", out var candidateSha1) && !string.IsNullOrWhiteSpace(candidateSha1))
                    {
                        libraryFile.ReleaseHash = candidateSha1;
                        updatedHash = true;
                    }
                    else if (candidateHashes.TryGetValue("CRC32", out var candidateCrc32) && !string.IsNullOrWhiteSpace(candidateCrc32))
                    {
                        libraryFile.ReleaseHash = candidateCrc32;
                        updatedHash = true;
                    }
                }

                if (string.IsNullOrWhiteSpace(libraryFile.ChdHash))
                {
                    if (candidateHashes.TryGetValue("CHD-SHA1", out var candidateChdSha1) && !string.IsNullOrWhiteSpace(candidateChdSha1))
                    {
                        libraryFile.ChdHash = candidateChdSha1;
                        updatedHash = true;
                    }
                    else if (candidateHashes.TryGetValue("CHD-RAW-SHA1", out var candidateChdRawSha1) && !string.IsNullOrWhiteSpace(candidateChdRawSha1))
                    {
                        libraryFile.ChdHash = candidateChdRawSha1;
                        updatedHash = true;
                    }
                }

                if (updatedHash)
                {
                    try
                    {
                        _mediaFileService.Update(libraryFile);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Failed to backfill hash metadata for library file {0}", libraryFile);
                    }
                }

                if (HashesMatch(hashes, candidateHashes))
                {
                    return libraryFile;
                }
            }

            return null;
        }

        private static bool HashesMatch(Dictionary<string, string> left, Dictionary<string, string> right)
        {
            if (left == null || right == null)
            {
                return false;
            }

            foreach (var key in new[] { "SHA-256", "SHA-1", "MD5", "CRC32" })
            {
                if (left.TryGetValue(key, out var leftVal) &&
                    right.TryGetValue(key, out var rightVal) &&
                    !string.IsNullOrWhiteSpace(leftVal) &&
                    string.Equals(leftVal, rightVal, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string CleanTitleForMatch(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var noExt = Path.GetFileNameWithoutExtension(title);
            return System.Text.RegularExpressions.Regex.Replace(noExt, @"\s*[(\[][^)\]]*[)\]]", string.Empty).Trim();
        }

        private static bool IsSupportedMultiGameArchiveExtension(string extension)
        {
            return ArchiveRepackService.IsArchiveExtension(extension);
        }

        private bool IsMultiGameZipArchive(string archivePath)
        {
            return ArchiveRepackService.IsMultiGameArchive(archivePath, _biosService);
        }

        private List<ImportResult> ProcessMultiGameZipArchive(FileInfo fileInfo, ImportMode importMode, Platform series, DownloadClientItem downloadClientItem, int archiveDepth = 0)
        {
            var folderPrefix = Path.GetFileNameWithoutExtension(fileInfo.Name) + "_extract_" + Guid.NewGuid().ToString("N")[..8];
            var extractDir = Path.Combine(fileInfo.DirectoryName ?? Path.GetTempPath(), folderPrefix);
            var effectiveImportMode = importMode == ImportMode.Auto
                ? ((downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy)
                : importMode;
            var preserveExtractDir = false;

            try
            {
                _importActivityService?.SetCurrentActivity("Extracting...");
                _logger.Info("Extracting multi-game archive {0} to {1} for collection import", fileInfo.FullName, extractDir);
                _diskProvider.EnsureFolder(extractDir);

                var fullExtractRoot = Path.GetFullPath(extractDir);
                if (!fullExtractRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
                {
                    fullExtractRoot += Path.DirectorySeparatorChar;
                }

                ArchiveRepackService.ForEachArchiveEntry(fileInfo.FullName, (rawKey, openStream) =>
                {
                    var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryName = Path.GetFileName(entryKey);
                    if (ArchiveRepackService.IsJunkEntry(entryKey, entryName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey))
                    {
                        return;
                    }

                    var destPath = ArchiveRepackService.ToSafeExtractPath(fullExtractRoot, entryKey, preserveRelativePaths: true);
                    if (string.IsNullOrWhiteSpace(destPath))
                    {
                        return;
                    }

                    var destParent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrWhiteSpace(destParent))
                    {
                        _diskProvider.EnsureFolder(destParent);
                    }

                    using var entryStream = openStream();
                    using var outputStream = File.Create(destPath);
                    entryStream.CopyTo(outputStream);
                });

                var parsedArchiveInfo = Parser.Parser.ParseTitle(Path.GetFileNameWithoutExtension(fileInfo.Name));
                var folderResults = ProcessFolder(new DirectoryInfo(extractDir), importMode, series, downloadClientItem, archiveDepth + 1, parsedArchiveInfo, isTemporaryExtractDir: true);

                if (_diskProvider.FolderExists(extractDir))
                {
                    DeleteEmptySubdirectories(extractDir);
                }

                var isExtractDirEmpty = _diskProvider.FolderExists(extractDir) &&
                                        !_diskProvider.GetFiles(extractDir, true).Any();

                var importedAny = folderResults.Any(i => i.Result == ImportResultType.Imported);
                var hasRemainingUnimportedFiles = folderResults.Any(i => i.Result == ImportResultType.Rejected) ||
                                                  (_diskProvider.FolderExists(extractDir) && !isExtractDirEmpty && !ShouldDeleteFolder(new DirectoryInfo(extractDir), series));

                if (effectiveImportMode == ImportMode.Move &&
                    ((importedAny && !hasRemainingUnimportedFiles) || isExtractDirEmpty))
                {
                    if (downloadClientItem == null && _diskProvider.FileExists(fileInfo.FullName))
                    {
                        _diskProvider.DeleteFile(fileInfo.FullName);
                    }
                }
                else if (downloadClientItem == null &&
                         effectiveImportMode == ImportMode.Move &&
                         importedAny &&
                         hasRemainingUnimportedFiles)
                {
                    preserveExtractDir = true;
                }

                return folderResults;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to extract multi-game archive {0}", fileInfo.FullName);
                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.ArchiveFile, $"Failed to extract multi-game archive: {ex.Message}")
                };
            }
            finally
            {
                if (!preserveExtractDir && _diskProvider.FolderExists(extractDir))
                {
                    try
                    {
                        _diskProvider.DeleteFolder(extractDir, true);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to clean up multi-game extraction folder {0}", extractDir);
                    }
                }
            }
        }

        private void DeleteEmptySubdirectories(string rootPath, HashSet<string> visited = null, int depth = 0)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || depth > 32 || !_diskProvider.FolderExists(rootPath))
            {
                return;
            }

            visited ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!visited.Add(rootPath))
            {
                return;
            }

            try
            {
                foreach (var subDir in _diskProvider.GetDirectories(rootPath))
                {
                    if (string.IsNullOrWhiteSpace(subDir) || visited.Contains(subDir))
                    {
                        continue;
                    }

                    DeleteEmptySubdirectories(subDir, visited, depth + 1);

                    if (!_diskProvider.GetFiles(subDir, false).Any() &&
                        !_diskProvider.GetDirectories(subDir).Any())
                    {
                        _logger.Debug("Deleting empty folder after import: {0}", subDir);
                        _diskProvider.DeleteFolder(subDir, false);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to clean up empty subdirectories in {0}", rootPath);
            }
        }

        private string GetCleanedUpFolderName(string folder)
        {
            folder = folder.Replace("_UNPACK_", "")
                           .Replace("_FAILED_", "");

            return folder;
        }

        private ImportResult FileIsLockedResult(string videoFile)
        {
            _logger.Debug("[{0}] is currently locked by another process, skipping", videoFile);
            return new ImportResult(new ImportDecision(new LocalGame { Path = videoFile }, new ImportRejection(ImportRejectionReason.FileLocked, "Locked file, try again later")), "Locked file, try again later");
        }

        private ImportResult UnknownSeriesResult(string message, string videoFile = null)
        {
            var localEpisode = videoFile == null ? null : new LocalGame { Path = videoFile };

            return new ImportResult(new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.UnknownPlatform, "Unknown Platform")), message);
        }

        private ImportResult RejectionResult(ImportRejectionReason reason, string message)
        {
            return new ImportResult(new ImportDecision(null, new ImportRejection(reason, message)), message);
        }

        private ImportResult CheckEmptyResultForIssue(string folder)
        {
            var files = _diskProvider.GetFiles(folder, true);
            var rejection = _rejectedFileExtensionService.GetRejection(files);

            if (rejection != null)
            {
                return RejectionResult(rejection.Reason, rejection.Message);
            }

            if (files.Any(file => FileExtensions.ArchiveExtensions.Contains(Path.GetExtension(file))))
            {
                return RejectionResult(ImportRejectionReason.ArchiveFile, "Archive file could not be extracted or contained no valid ROM files");
            }

            return null;
        }

        private static bool ShouldExtractRejectedArchive(ImportDecision decision)
        {
            if (decision == null || decision.Approved)
            {
                return false;
            }

            var decisionPath = decision.LocalEpisode?.Path;
            if (string.IsNullOrWhiteSpace(decisionPath) ||
                !IsExtractableArchiveFile(decisionPath) ||
                ArchiveRepackService.IsNonRomArchiveJunkFile(decisionPath) ||
                ArchiveRepackService.IsSplitChipRomZip(decisionPath, decision.LocalEpisode?.Series?.TitleSlug) ||
                !File.Exists(decisionPath))
            {
                return false;
            }

            var reasons = decision.Rejections?.Select(r => r.Reason).ToList() ?? new List<ImportRejectionReason>();
            if (reasons.Any(r => r is ImportRejectionReason.DangerousFile or
                                     ImportRejectionReason.ExecutableFile or
                                     ImportRejectionReason.UserRejectedExtension or
                                     ImportRejectionReason.DuplicateLibraryHash))
            {
                return false;
            }

            var onlyAlreadyImported = reasons.Count > 0 && reasons.All(r => r == ImportRejectionReason.GameAlreadyImported);
            if (onlyAlreadyImported && !ArchiveRepackService.HasNestedArchiveEntries(decisionPath))
            {
                return false;
            }

            return true;
        }

        private static bool IsExtractableArchiveFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            if (filePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var ext = Path.GetExtension(filePath);
            return !string.IsNullOrWhiteSpace(ext) && FileExtensions.ArchiveExtensions.Contains(ext);
        }

        private List<string> GetUnhandledArchiveFiles(string folderPath, IEnumerable<string> alreadyHandledFiles, string platformSlug = null)
        {
            var allFiles = (_diskProvider.GetFiles(folderPath, true) ?? Array.Empty<string>()).ToList();
            if (allFiles.Count == 0)
            {
                return new List<string>();
            }

            var handledSet = alreadyHandledFiles != null
                ? new HashSet<string>(alreadyHandledFiles, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var allFileSet = new HashSet<string>(allFiles, StringComparer.OrdinalIgnoreCase);
            var archives = new List<string>();

            foreach (var file in allFiles.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(file) ||
                    handledSet.Contains(file) ||
                    (_biosService != null && _biosService.IsKnownBiosFileName(Path.GetFileName(file))) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(file) ||
                    ArchiveRepackService.IsSplitChipRomZip(file, platformSlug) ||
                    !IsExtractableArchiveFile(file) ||
                    !File.Exists(file))
                {
                    continue;
                }

                if (SecondaryPartRarRegex.IsMatch(file))
                {
                    continue;
                }

                var ext = Path.GetExtension(file);
                if (string.Equals(ext, ".r00", StringComparison.OrdinalIgnoreCase))
                {
                    var matchingRar = Path.ChangeExtension(file, ".rar");
                    if (allFileSet.Contains(matchingRar))
                    {
                        continue;
                    }
                }

                archives.Add(file);
            }

            return archives;
        }

        private static List<FileInfo> GetArchiveVolumeFiles(FileInfo archiveFile)
        {
            var dir = archiveFile.DirectoryName;
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                return new List<FileInfo> { archiveFile };
            }

            var partMatch = MultiPartRarRegex.Match(archiveFile.Name);
            if (partMatch.Success)
            {
                var baseName = partMatch.Groups["base"].Value;
                return Directory.GetFiles(dir)
                    .Where(f =>
                    {
                        var m = MultiPartRarRegex.Match(Path.GetFileName(f));
                        return m.Success && string.Equals(m.Groups["base"].Value, baseName, StringComparison.OrdinalIgnoreCase);
                    })
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => new FileInfo(f))
                    .ToList();
            }

            if (string.Equals(archiveFile.Extension, ".rar", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(archiveFile.Extension, ".r00", StringComparison.OrdinalIgnoreCase))
            {
                var stem = Path.GetFileNameWithoutExtension(archiveFile.Name);
                var volumes = Directory.GetFiles(dir)
                    .Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase) &&
                                LegacyRarPartRegex.IsMatch(f))
                    .OrderBy(f => string.Equals(Path.GetExtension(f), ".rar", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => new FileInfo(f))
                    .ToList();

                if (volumes.Count > 0)
                {
                    return volumes;
                }
            }

            return new List<FileInfo> { archiveFile };
        }

        private List<ImportResult> ProcessExtractedArchiveFile(
            FileInfo archiveFile,
            ImportMode importMode,
            Platform series,
            DownloadClientItem downloadClientItem,
            ParsedGameInfo parentFolderInfo,
            int archiveDepth)
        {
            if (ArchiveRepackService.IsNonRomArchiveJunkFile(archiveFile.FullName))
            {
                _logger.Debug("Skipping non-ROM bonus archive: {0}", archiveFile.FullName);
                return new List<ImportResult>();
            }

            var baseDir = archiveFile.DirectoryName;
            var folderPrefix = Path.GetFileNameWithoutExtension(archiveFile.Name) + "_extract_" + Guid.NewGuid().ToString("N")[..8];
            var extractDir = !string.IsNullOrWhiteSpace(baseDir)
                ? Path.Combine(baseDir, folderPrefix)
                : Path.Combine(Path.GetTempPath(), folderPrefix);

            var effectiveImportMode = importMode == ImportMode.Auto
                ? ((downloadClientItem == null || downloadClientItem.CanMoveFiles) ? ImportMode.Move : ImportMode.Copy)
                : importMode;

            try
            {
                _importActivityService?.SetCurrentActivity("Extracting...");
                _logger.Info("Extracting archive {0} to {1} for automatic import verification", archiveFile.FullName, extractDir);

                try
                {
                    Directory.CreateDirectory(extractDir);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    _logger.Trace(ex, "Unable to prepare archive extract directory {0}", extractDir);
                    extractDir = Path.Combine(Path.GetTempPath(), folderPrefix);
                    Directory.CreateDirectory(extractDir);
                }

                var volumeFiles = GetArchiveVolumeFiles(archiveFile);
                ExtractArchiveToDirectory(archiveFile, volumeFiles, extractDir);

                var parsedArchiveInfo = parentFolderInfo ?? Parser.Parser.ParseTitle(Path.GetFileNameWithoutExtension(archiveFile.Name));
                var folderResults = ProcessFolder(new DirectoryInfo(extractDir), effectiveImportMode, series, downloadClientItem, archiveDepth + 1, parsedArchiveInfo, isTemporaryExtractDir: true);

                if (folderResults == null || folderResults.Count == 0)
                {
                    var emptyMessage = $"Extracted archive '{archiveFile.Name}' did not contain any valid importable ROM files";
                    _logger.Warn(emptyMessage);
                    return new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame { Path = archiveFile.FullName },
                                new ImportRejection(ImportRejectionReason.ArchiveFile, emptyMessage)),
                            emptyMessage)
                    };
                }

                if (effectiveImportMode == ImportMode.Move &&
                    folderResults.Any(r => r.Result == ImportResultType.Imported) &&
                    !folderResults.Any(r => r.Result == ImportResultType.Rejected))
                {
                    foreach (var volume in volumeFiles)
                    {
                        try
                        {
                            if (_diskProvider.FileExists(volume.FullName))
                            {
                                _diskProvider.DeleteFile(volume.FullName);
                            }
                            else if (File.Exists(volume.FullName))
                            {
                                File.Delete(volume.FullName);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.Debug(ex, "Unable to delete source archive volume {0} after successful import", volume.FullName);
                        }
                    }
                }

                return folderResults;
            }
            catch (Exception ex)
            {
                var errorMessage = $"Failed to extract archive '{archiveFile.Name}': {ex.Message}";
                _logger.Warn(ex, "Failed to extract archive {0}", archiveFile.FullName);
                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.ArchiveFile, errorMessage)
                };
            }
            finally
            {
                if (Directory.Exists(extractDir))
                {
                    try
                    {
                        Directory.Delete(extractDir, true);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to clean up temporary extraction folder {0}", extractDir);
                    }
                }
            }
        }

        private static void ExtractArchiveToDirectory(FileInfo archiveFile, IReadOnlyList<FileInfo> volumeFiles, string destinationDirectory)
        {
            var destRootFull = Path.GetFullPath(destinationDirectory);
            if (!destRootFull.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                destRootFull += Path.DirectorySeparatorChar;
            }

            var fileName = archiveFile.Name;
            var ext = archiveFile.Extension?.ToLowerInvariant() ?? string.Empty;

            var isStreamReaderFormat = fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                                       fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase) ||
                                       ext is ".tgz" or ".tbz2" or ".tb2" or ".gz" or ".bz2" or ".tar";

            if (isStreamReaderFormat)
            {
                try
                {
                    using var fs = File.OpenRead(archiveFile.FullName);
                    using var reader = ReaderFactory.OpenReader(fs);
                    while (reader.MoveToNextEntry())
                    {
                        if (reader.Entry.IsDirectory)
                        {
                            continue;
                        }

                        var rawKey = ArchiveRepackService.NormalizeArchiveEntryPath(reader.Entry.Key);
                        var entryName = Path.GetFileName(rawKey);
                        if (string.IsNullOrWhiteSpace(rawKey) || (string.Equals(entryName, "data", StringComparison.OrdinalIgnoreCase) && ext is ".gz" or ".bz2"))
                        {
                            var fallbackName = Path.GetFileNameWithoutExtension(archiveFile.Name);
                            if (string.IsNullOrWhiteSpace(fallbackName))
                            {
                                continue;
                            }

                            rawKey = fallbackName;
                            entryName = fallbackName;
                        }

                        if (ArchiveRepackService.IsJunkEntry(rawKey, entryName))
                        {
                            continue;
                        }

                        var destPath = ArchiveRepackService.ToSafeExtractPath(destRootFull, rawKey, preserveRelativePaths: true);
                        if (string.IsNullOrWhiteSpace(destPath))
                        {
                            continue;
                        }

                        var destParent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrWhiteSpace(destParent))
                        {
                            Directory.CreateDirectory(destParent);
                        }

                        reader.WriteEntryToFile(destPath, new ExtractionOptions { ExtractFullPath = false, Overwrite = true });
                    }

                    return;
                }
                catch when (ext == ".tar")
                {
                    // Fall back to ArchiveFactory for plain .tar if reader fails
                }
            }

            try
            {
                ArchiveRepackService.ForEachArchiveEntry(
                    archiveFile.FullName,
                    (rawKey, openStream) =>
                    {
                        var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                        var entryName = Path.GetFileName(entryKey);
                        if (ArchiveRepackService.IsJunkEntry(entryKey, entryName))
                        {
                            return;
                        }

                        var destPath = ArchiveRepackService.ToSafeExtractPath(destRootFull, entryKey, preserveRelativePaths: true);
                        if (string.IsNullOrWhiteSpace(destPath))
                        {
                            return;
                        }

                        var destParent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrWhiteSpace(destParent))
                        {
                            Directory.CreateDirectory(destParent);
                        }

                        using var entryStream = openStream();
                        using var outputStream = File.Create(destPath);
                        entryStream.CopyTo(outputStream);
                    },
                    volumeFiles);
            }
            catch (Exception) when (ext is ".rar" or ".7z")
            {
                if (!TryExtractArchiveWith7zCli(archiveFile.FullName, destRootFull))
                {
                    throw;
                }
            }
        }

        private static bool TryExtractArchiveWith7zCli(string archivePath, string destinationDirectory)
        {
            foreach (var exe in new[] { "7z", "7zz", "7za" })
            {
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = $"x -y -o\"{destinationDirectory.TrimEnd('\\', '/')}\" \"{archivePath}\"",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    using var proc = System.Diagnostics.Process.Start(psi);
                    if (proc == null)
                    {
                        continue;
                    }

                    proc.WaitForExit(120000);
                    if (proc.ExitCode == 0)
                    {
                        foreach (var file in Directory.GetFiles(destinationDirectory, "*", SearchOption.AllDirectories))
                        {
                            var fileName = Path.GetFileName(file);
                            if (ArchiveRepackService.IsJunkEntry(file, fileName))
                            {
                                try
                                {
                                    File.Delete(file);
                                }
                                catch (Exception)
                                {
                                    // Best effort junk cleanup
                                }
                            }
                        }

                        return true;
                    }
                }
                catch (Exception)
                {
                    // Try next 7z binary candidate
                }
            }

            return false;
        }

        private void LogInaccessiblePathError(string path)
        {
            if (_runtimeInfo.IsWindowsService)
            {
                var mounts = _diskProvider.GetMounts();
                var mount = mounts.FirstOrDefault(m => m.RootDirectory == Path.GetPathRoot(path));

                if (mount == null)
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. Unable to find a volume mounted for the path. If you're using a mapped network drive see the FAQ for more info", path);
                    return;
                }

                if (mount.DriveType == DriveType.Network)
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. It's recommended to avoid mapped network drives when running as a Windows service. See the FAQ for more info", path);
                    return;
                }
            }

            if (OsInfo.IsWindows)
            {
                if (path.StartsWith(@"\\"))
                {
                    _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. Ensure the user running Controllarr has access to the network share", path);
                    return;
                }
            }

            _logger.Error("Import failed, path does not exist or is not accessible by Controllarr: {0}. Ensure the path exists and the user running Controllarr has the correct permissions to access this file/folder", path);
        }
    }
}
