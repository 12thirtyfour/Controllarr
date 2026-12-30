using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.Patching;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Queue;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public interface IDownloadedGamesImportService
    {
        List<ImportResult> ProcessRootFolder(DirectoryInfo directoryInfo);
        List<ImportResult> ProcessPath(string path, ImportMode importMode = ImportMode.Auto, Platform series = null, DownloadClientItem downloadClientItem = null);
        bool ShouldDeleteFolder(DirectoryInfo directoryInfo, Platform series);
    }

    public partial class DownloadedGamesImportService : IDownloadedGamesImportService
    {
        private const int MaxArchiveExtractionDepth = 5;

        private readonly IDiskProvider _diskProvider;
        private readonly IDiskScanService _diskScanService;
        private readonly IPlatformService _platformService;
        private readonly IParsingService _parsingService;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IImportApprovedGames _importApprovedGames;
        private readonly IRuntimeInfo _runtimeInfo;
        private readonly IConfigService _configService;
        private readonly IRejectedFileExtensionService _rejectedFileExtensionService;
        private readonly IRomPatchingService _romPatchingService;
        private readonly IBiosService _biosService;
        private readonly IImportActivityService _importActivityService;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly IRomIntakePipeline _romIntakePipeline;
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
                                               IRomIntakePipeline romIntakePipeline,
                                               Logger logger,
                                               IRomPatchingService romPatchingService = null,
                                               IBiosService biosService = null,
                                               IImportActivityService importActivityService = null,
                                               ITrackedDownloadService trackedDownloadService = null)
        {
            Ensure.That(romIntakePipeline, () => romIntakePipeline).IsNotNull();

            _diskProvider = diskProvider;
            _diskScanService = diskScanService;
            _platformService = seriesService;
            _parsingService = parsingService;
            _importDecisionMaker = importDecisionMaker;
            _importApprovedGames = importApprovedEpisodes;
            _runtimeInfo = runtimeInfo;
            _configService = configService;
            _rejectedFileExtensionService = rejectedFileExtensionService;
            _romIntakePipeline = romIntakePipeline;
            _romPatchingService = romPatchingService;
            _biosService = biosService;
            _importActivityService = importActivityService;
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

            foreach (var romFile in _diskScanService.GetVideoFiles(directoryInfo.FullName, false))
            {
                var fileResults = ProcessFile(new FileInfo(romFile), ImportMode.Auto, null);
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
                var romFiles = _diskScanService.GetVideoFiles(directoryInfo.FullName);

                foreach (var romFile in romFiles)
                {
                    var gameParseResult = Parser.Parser.ParseTitle(Path.GetFileName(romFile));

                    if (gameParseResult == null)
                    {
                        var ext = Path.GetExtension(romFile);
                        var romParseResult = !ext.IsNullOrWhiteSpace() && MediaFileExtensions.Extensions.Contains(ext)
                            ? RomParser.ParseRomName(romFile)
                            : null;

                        if (romParseResult != null && !string.IsNullOrWhiteSpace(romParseResult.GameTitle))
                        {
                            _logger.Debug("Unimported ROM file detected: [{0}]", romFile);
                            return false;
                        }

                        _logger.Warn("Unable to parse file on import: [{0}]", romFile);
                        return false;
                    }

                    _logger.Warn("Unimported ROM file detected: [{0}]", romFile);
                    return false;
                }

                var rarFiles = _diskProvider.GetFiles(directoryInfo.FullName, true).Where(f =>
                    Path.GetExtension(f).Equals(".rar",
                        StringComparison.OrdinalIgnoreCase));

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
            var platform = _parsingService.GetSeries(cleanedUpName);

            if (platform == null)
            {
                platform = _romIntakePipeline.IdentifyPlatformForPath(directoryInfo.FullName);
                if (platform != null)
                {
                    _logger.Info("Resolved unknown folder '{0}' to platform '{1}' via DAT hash match", cleanedUpName, platform.Title);
                }
            }

            if (platform == null)
            {
                _logger.Debug("Unknown Platform {0}", cleanedUpName);

                return new List<ImportResult>
                       {
                           UnknownPlatformResult("Unknown Platform")
                       };
            }

            return ProcessFolder(directoryInfo, importMode, platform, downloadClientItem);
        }

        private List<ImportResult> ProcessFolder(DirectoryInfo directoryInfo, ImportMode importMode, Platform platform, DownloadClientItem downloadClientItem, int archiveDepth = 0, ParsedGameInfo overrideFolderInfo = null, bool isTemporaryExtractDir = false)
        {
            if (_platformService.SeriesPathExists(directoryInfo.FullName))
            {
                _logger.Warn("Unable to process folder that is mapped to an existing platform");
                return new List<ImportResult>
                {
                    RejectionResult(ImportRejectionReason.PlatformFolder, "Import path is mapped to a platform folder")
                };
            }

            var folderInfo = overrideFolderInfo ?? (isTemporaryExtractDir ? null : Parser.Parser.ParseTitle(directoryInfo.Name));
            var romFiles = _diskScanService.FilterPaths(directoryInfo.FullName, _diskScanService.GetVideoFiles(directoryInfo.FullName));
            var downloadClientItemInfo = downloadClientItem == null ? null : Parser.Parser.ParseTitle(downloadClientItem.Title);

            if (downloadClientItem == null)
            {
                foreach (var romFile in romFiles)
                {
                    if (_diskProvider.IsFileLocked(romFile))
                    {
                        return new List<ImportResult>
                               {
                                   FileIsLockedResult(romFile)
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

            if (_biosService != null && platform != null)
            {
                try
                {
                    var allCandidateFiles = _diskProvider.GetFiles(directoryInfo.FullName, true);
                    foreach (var candidateFile in allCandidateFiles)
                    {
                        var fileName = Path.GetFileName(candidateFile);
                        var isKnownBios = _biosService.IsKnownBiosFileName(fileName);
                        var isBiosNamed = !isKnownBios && RegionHelper.IsBios(fileName);
                        var isInBiosDir = candidateFile.Contains($"{Path.DirectorySeparatorChar}BIOS{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                                          candidateFile.Contains($"{Path.DirectorySeparatorChar}bios{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                                          candidateFile.Contains("/BIOS/", StringComparison.OrdinalIgnoreCase) ||
                                          candidateFile.Contains("/bios/", StringComparison.OrdinalIgnoreCase);

                        // Never treat a multi-game ROM pack (e.g. "Console Complete ROMs + BIOS.zip") as a standalone BIOS archive
                        var isMultiGamePack = isBiosNamed &&
                                              IsSupportedMultiGameArchiveExtension(Path.GetExtension(candidateFile)) &&
                                              IsMultiGameZipArchive(candidateFile);

                        if (isKnownBios || (isBiosNamed && !isMultiGamePack) || isInBiosDir)
                        {
                            var processed = _biosService.ProcessCandidateBiosFile(candidateFile, platform, move: importMode == ImportMode.Move);
                            if (isKnownBios || (isBiosNamed && !isMultiGamePack) || processed)
                            {
                                handledPaths.Add(candidateFile);
                            }

                            if (processed)
                            {
                                _logger.Info("Imported and verified BIOS file {0} from download for {1}", fileName, platform.Title);
                                patchResults.Add(new ImportResult(new ImportDecision(new LocalGame
                                {
                                    Path = Path.Combine(platform.Path, "BIOS", fileName),
                                    Series = platform
                                })));
                            }
                            else if (isBiosNamed && !isMultiGamePack)
                            {
                                _logger.Debug("Skipping non-catalog BIOS file {0} in download folder for {1}", fileName, platform.Title);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Error processing candidate BIOS files in download folder {0}", directoryInfo.FullName);
                }
            }

            var remainingRomFiles = new List<string>();

            foreach (var candidateFile in romFiles)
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
                    patchResults.AddRange(ProcessMultiGameZipArchive(new FileInfo(candidateFile), importMode, platform, downloadClientItem, archiveDepth));
                    continue;
                }

                if (_romPatchingService != null &&
                    !string.IsNullOrWhiteSpace(ext) &&
                    MediaFileExtensions.PatchExtensions.Contains(ext))
                {
                    var patchOutcome = _romPatchingService.TryApplyPatchFileForSeries(candidateFile, platform);
                    handledPaths.Add(candidateFile);
                    if (patchOutcome != null && patchOutcome.Success)
                    {
                        patchResults.Add(new ImportResult(new ImportDecision(new LocalGame
                        {
                            Path = patchOutcome.OutputRomPath ?? candidateFile,
                            Series = platform
                        })));
                    }
                    else
                    {
                        var patchMessage = !string.IsNullOrWhiteSpace(patchOutcome?.Message)
                            ? patchOutcome.Message
                            : $"Patch file '{Path.GetFileName(candidateFile)}' could not be applied to a matching base ROM in your library";
                        patchResults.Add(RejectionResult(ImportRejectionReason.UnsupportedExtension, patchMessage));
                    }

                    continue;
                }

                remainingRomFiles.Add(candidateFile);
            }

            _importActivityService?.SetCurrentActivity("Verifying Hash...");
            var decisions = _importDecisionMaker.GetImportDecisions(remainingRomFiles, platform, downloadClientItem, downloadClientItemInfo, folderInfo, true);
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

            var importResults = ImportDecisionsWithArchiveExtraction(directOrSingleDecisions, importMode, platform, downloadClientItem) ?? new List<ImportResult>();

            foreach (var rejectedArchiveDecision in nestedArchiveDecisionsToExtract)
            {
                var nestedResults = ProcessExtractedArchiveFile(
                    new FileInfo(rejectedArchiveDecision.LocalEpisode.Path),
                    importMode,
                    platform,
                    downloadClientItem,
                    folderInfo,
                    archiveDepth);

                if (nestedResults != null && nestedResults.Count > 0)
                {
                    importResults.AddRange(nestedResults);
                }
                else
                {
                    importResults.AddRange(ImportDecisionsWithArchiveExtraction(new List<ImportDecision> { rejectedArchiveDecision }, importMode, platform, downloadClientItem) ?? new List<ImportResult>());
                }
            }

            importResults.AddRange(patchResults);

            if (archiveDepth < MaxArchiveExtractionDepth)
            {
                var unhandledArchives = GetUnhandledArchiveFiles(directoryInfo.FullName, handledPaths, platform?.TitleSlug);
                foreach (var archivePath in unhandledArchives)
                {
                    importResults.AddRange(ProcessExtractedArchiveFile(
                        new FileInfo(archivePath),
                        importMode,
                        platform,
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

                if (_diskProvider.FolderExists(directoryInfo.FullName) && ShouldDeleteFolder(directoryInfo, platform))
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
            var platform = _parsingService.GetSeries(Path.GetFileNameWithoutExtension(fileInfo.Name));

            if (platform == null)
            {
                platform = _romIntakePipeline.IdentifyPlatformForPath(fileInfo.FullName);
                if (platform != null)
                {
                    _logger.Info("Resolved unknown file '{0}' to platform '{1}' via DAT hash match", fileInfo.Name, platform.Title);
                }
            }

            if (platform == null)
            {
                _logger.Debug("Unknown Platform for file: {0}", fileInfo.Name);

                return new List<ImportResult>
                       {
                           UnknownPlatformResult(string.Format("Unknown Platform for file: {0}", fileInfo.Name), fileInfo.FullName)
                       };
            }

            return ProcessFile(fileInfo, importMode, platform, downloadClientItem);
        }

        private List<ImportResult> ProcessFile(FileInfo fileInfo, ImportMode importMode, Platform platform, DownloadClientItem downloadClientItem, int archiveDepth = 0)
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

            if (_biosService != null && platform != null && (_biosService.IsKnownBiosFileName(fileInfo.Name) || RegionHelper.IsBios(fileInfo.Name)))
            {
                var processed = _biosService.ProcessCandidateBiosFile(fileInfo.FullName, platform, move: importMode == ImportMode.Move);
                if (processed)
                {
                    _logger.Info("Imported and verified downloaded BIOS file {0} for {1}", fileInfo.Name, platform.Title);
                    return new List<ImportResult>
                    {
                        new ImportResult(new ImportDecision(new LocalGame
                        {
                            Path = Path.Combine(platform.Path, "BIOS", fileInfo.Name),
                            Series = platform
                        }))
                    };
                }
            }

            if (extension.IsNullOrWhiteSpace() || !MediaFileExtensions.Extensions.Contains(extension))
            {
                if (archiveDepth < MaxArchiveExtractionDepth &&
                    ArchiveIntakeExtractor.IsExtractableArchiveFile(fileInfo.FullName) &&
                    !ArchiveRepackService.IsNonRomArchiveJunkFile(fileInfo.FullName) &&
                    File.Exists(fileInfo.FullName))
                {
                    return ProcessExtractedArchiveFile(fileInfo, importMode, platform, downloadClientItem, null, archiveDepth);
                }

                var crossMatch = TryHandleNoWastedDownload(fileInfo, platform, importMode, downloadClientItem, null);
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
                var patchOutcome = _romPatchingService.TryApplyPatchFileForSeries(fileInfo.FullName, platform);
                if (patchOutcome != null && patchOutcome.Success)
                {
                    var patchedGame = new LocalGame
                    {
                        Path = patchOutcome.OutputRomPath ?? fileInfo.FullName,
                        Series = platform
                    };

                    return new List<ImportResult>
                    {
                        new ImportResult(new ImportDecision(patchedGame))
                    };
                }
            }

            if (archiveDepth < MaxArchiveExtractionDepth &&
                IsSupportedMultiGameArchiveExtension(extension) &&
                IsMultiGameZipArchive(fileInfo.FullName))
            {
                return ProcessMultiGameZipArchive(fileInfo, importMode, platform, downloadClientItem, archiveDepth);
            }

            var downloadClientItemInfo = downloadClientItem == null ? null : Parser.Parser.ParseTitle(downloadClientItem.Title);
            var decisions = _importDecisionMaker.GetImportDecisions(new List<string>() { fileInfo.FullName }, platform, downloadClientItem, downloadClientItemInfo, null, true);

            if (decisions != null && decisions.Any() && decisions.All(d => !d.Approved))
            {
                if (archiveDepth < MaxArchiveExtractionDepth &&
                    decisions.All(ShouldExtractRejectedArchive))
                {
                    var nestedResults = ProcessExtractedArchiveFile(fileInfo, importMode, platform, downloadClientItem, null, archiveDepth);
                    if (nestedResults != null && nestedResults.Count > 0)
                    {
                        return nestedResults;
                    }
                }

                if (decisions.All(d => d?.Rejections?.Any(r => r.Reason == ImportRejectionReason.UnverifiedRomHash) == true))
                {
                    var convertedDiscResults = TryConvertAndVerifyDiscFile(fileInfo, platform, importMode, downloadClientItem, downloadClientItemInfo);
                    if (convertedDiscResults != null && convertedDiscResults.Count > 0)
                    {
                        return convertedDiscResults;
                    }
                }

                var firstDecision = decisions.First();
                var crossMatch = TryHandleNoWastedDownload(fileInfo, platform, importMode, downloadClientItem, firstDecision.LocalEpisode);
                if (crossMatch != null)
                {
                    return crossMatch;
                }
            }

            return ImportDecisionsWithArchiveExtraction(decisions, importMode, platform, downloadClientItem);
        }
    }
}
