using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.MediaFiles.Synchronization;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Organizer;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Queue;
using Controllarr.Core.RootFolders;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public interface IMoveRomFiles
    {
        RomFile MoveEpisodeFile(RomFile romFile, Platform platform);
        RomFile MoveEpisodeFile(RomFile romFile, LocalGame localGame);
        RomFile CopyEpisodeFile(RomFile romFile, LocalGame localGame);
    }

    public class RomFileMovingService : IMoveRomFiles
    {
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly Regex DiscSuffixRegex = new Regex(
            @"\s*\(\s*(?:Disc|Disk|CD|Side|GD-ROM)\s*(?:\d+(?:\s*of\s*\d+)?|[A-Z])\s*\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HexCrcTagRegex = new Regex(
            @"^[0-9A-Fa-f]{8}$",
            RegexOptions.Compiled);

        private static readonly Regex ParentheticalGroupRegex = new Regex(
            @"\(([^)]+)\)",
            RegexOptions.Compiled);

        private static readonly Regex PlainRegionOrLanguageTagRegex = new Regex(
            @"^(?:USA|Europe|Japan|World|Australia|Canada|Brazil|Korea|China|Taiwan|Asia|France|Germany|Spain|Italy|Netherlands|Sweden|Denmark|Norway|Finland|Portugal|Russia|Poland|Greece|UK|EU|US|JP|U|E|J|W|En|Fr|De|Es|It|Ja|Nl|Pt|Sv|No|Da|Fi|Ko|Zh)(?:\s*,\s*(?:USA|Europe|Japan|World|Australia|Canada|Brazil|Korea|China|Taiwan|Asia|France|Germany|Spain|Italy|Netherlands|Sweden|Denmark|Norway|Finland|Portugal|Russia|Poland|Greece|UK|EU|US|JP|U|E|J|W|En|Fr|De|Es|It|Ja|Nl|Pt|Sv|No|Da|Fi|Ko|Zh))*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly ConcurrentDictionary<string, object> DestinationDirectoryLocks = new(StringComparer.OrdinalIgnoreCase);

        private readonly IGameService _gameService;
        private readonly IBuildFileNames _buildFileNames;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IDiskProvider _diskProvider;
        private readonly IMediaFileAttributeService _mediaFileAttributeService;
        private readonly IImportScript _scriptImportDecider;
        private readonly IRootFolderService _rootFolderService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IConfigService _configService;
        private readonly ISidecarSaveService _sidecarSaveService;
        private readonly IDiscCompressionService _discCompressionService;
        private readonly IArchiveRepackService _archiveRepackService;
        private readonly IImportActivityService _importActivityService;
        private readonly Logger _logger;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IChdCacheService _chdCacheService;

        public RomFileMovingService(IGameService gameService,
                                IBuildFileNames buildFileNames,
                                IDiskTransferService diskTransferService,
                                IDiskProvider diskProvider,
                                IMediaFileAttributeService mediaFileAttributeService,
                                IImportScript scriptImportDecider,
                                IRootFolderService rootFolderService,
                                IEventAggregator eventAggregator,
                                IConfigService configService,
                                Logger logger,
                                ISidecarSaveService sidecarSaveService = null,
                                IDiscCompressionService discCompressionService = null,
                                IArchiveRepackService archiveRepackService = null,
                                IImportActivityService importActivityService = null,
                                IFileHashCacheService fileHashCacheService = null,
                                IChdCacheService chdCacheService = null)
        {
            _gameService = gameService;
            _buildFileNames = buildFileNames;
            _diskTransferService = diskTransferService;
            _diskProvider = diskProvider;
            _mediaFileAttributeService = mediaFileAttributeService;
            _scriptImportDecider = scriptImportDecider;
            _rootFolderService = rootFolderService;
            _eventAggregator = eventAggregator;
            _configService = configService;
            _logger = logger;
            _sidecarSaveService = sidecarSaveService;
            _discCompressionService = discCompressionService;
            _archiveRepackService = archiveRepackService;
            _importActivityService = importActivityService;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            _chdCacheService = chdCacheService ?? UnmanagedDiskScanner.DefaultChdCache;
        }

        public RomFile MoveEpisodeFile(RomFile romFile, Platform platform)
        {
            var games = _gameService.GetEpisodesByFileId(romFile.Id);
            return MoveRomFile(romFile, platform, games);
        }

        private RomFile MoveRomFile(RomFile romFile, Platform platform, List<Game> games)
        {
            var filePath = _buildFileNames.BuildFilePath(games, platform, romFile, MediaFileExtensions.GetRomExtension(romFile.RelativePath));

            EnsureGameFolder(romFile, platform, games.Select(v => v.RegionNumber).First(), filePath);

            _logger.Debug("Renaming ROM file: {0} to {1}", romFile, filePath);

            return TransferFile(romFile, platform, games, filePath, TransferMode.Move);
        }

        public RomFile MoveEpisodeFile(RomFile romFile, LocalGame localGame)
        {
            var filePath = _buildFileNames.BuildFilePath(localGame.Episodes, localGame.Series, romFile, MediaFileExtensions.GetRomExtension(localGame.Path));

            EnsureGameFolder(romFile, localGame, filePath);

            _logger.Debug("Moving ROM file: {0} to {1}", romFile.Path, filePath);

            return TransferFile(romFile, localGame.Series, localGame.Episodes, filePath, TransferMode.Move, localGame);
        }

        public RomFile CopyEpisodeFile(RomFile romFile, LocalGame localGame)
        {
            var filePath = _buildFileNames.BuildFilePath(localGame.Episodes, localGame.Series, romFile, MediaFileExtensions.GetRomExtension(localGame.Path));

            EnsureGameFolder(romFile, localGame, filePath);

            if (_configService.CopyUsingHardlinks)
            {
                _logger.Debug("Attempting to hardlink ROM file: {0} to {1}", romFile.Path, filePath);
                return TransferFile(romFile, localGame.Series, localGame.Episodes, filePath, TransferMode.HardLinkOrCopy, localGame);
            }

            _logger.Debug("Copying ROM file: {0} to {1}", romFile.Path, filePath);
            return TransferFile(romFile, localGame.Series, localGame.Episodes, filePath, TransferMode.Copy, localGame);
        }

        private RomFile TransferFile(RomFile romFile, Platform platform, List<Game> games, string destinationFilePath, TransferMode mode, LocalGame localGame = null)
        {
            Ensure.That(romFile, () => romFile).IsNotNull();
            Ensure.That(platform, () => platform).IsNotNull();
            Ensure.That(destinationFilePath, () => destinationFilePath).IsValidPath(PathValidationType.CurrentOs);

            var romFilePath = romFile.Path ?? Path.Combine(platform.Path, romFile.RelativePath);

            if (!_diskProvider.FileExists(romFilePath))
            {
                throw new FileNotFoundException("ROM file path does not exist", romFilePath);
            }

            if (romFilePath.PathEquals(destinationFilePath, StringComparison.Ordinal))
            {
                if (File.Exists(destinationFilePath) && ShouldPostProcessInPlace(destinationFilePath, platform))
                {
                    PostProcessRomFile(ref destinationFilePath, romFile, platform);
                    return romFile;
                }

                throw new SameFilenameException("File not moved, source and destination are the same", romFilePath);
            }

            var overwriteExistingDestination = false;

            if (!romFilePath.PathEquals(destinationFilePath) && DestinationExists(destinationFilePath))
            {
                if (IsIdenticalRomFileOnDisk(romFilePath, destinationFilePath))
                {
                    overwriteExistingDestination = true;
                    _logger.Info("Destination '{0}' already exists with an identical ROM; replacing in place instead of creating a duplicate.", destinationFilePath);
                }
                else
                {
                    var originalDestination = destinationFilePath;
                    destinationFilePath = ResolveCollisionFreeDestinationPath(destinationFilePath, romFilePath, romFile, games, localGame);

                    if (romFilePath.PathEquals(destinationFilePath, StringComparison.Ordinal))
                    {
                        if (File.Exists(destinationFilePath) && ShouldPostProcessInPlace(destinationFilePath, platform))
                        {
                            PostProcessRomFile(ref destinationFilePath, romFile, platform);
                            return romFile;
                        }

                        throw new SameFilenameException("File not moved, source and destination are the same", romFilePath);
                    }

                    _logger.Info("Destination '{0}' already exists for another ROM; disambiguating destination to '{1}' to prevent overwrite.", originalDestination, destinationFilePath);
                }
            }

            romFile.RelativePath = platform.Path.GetRelativePath(destinationFilePath);

            if (localGame is not null)
            {
                localGame.FileNameBeforeRename = romFile.RelativePath;
            }

            var sidecarMode = (mode == TransferMode.Copy || mode == TransferMode.HardLinkOrCopy)
                ? ImportMode.Copy
                : ImportMode.Move;

            var stagedPreprocessed = false;
            var discCompressionAttempted = false;
            var originalRomFilePath = romFilePath;
            string tempStagingDir = null;
            string tempUnwrapDir = null;

            if (localGame is not null && _scriptImportDecider.TryImport(romFilePath, destinationFilePath, localGame, romFile, mode) is var scriptImportDecision && scriptImportDecision != ScriptImportDecision.DeferMove)
            {
                if (scriptImportDecision == ScriptImportDecision.RenameRequested)
                {
                    try
                    {
                        MoveRomFile(romFile, platform, romFile.Games);
                    }
                    catch (SameFilenameException)
                    {
                        _logger.Debug("No rename was required. File already exists at destination.");
                    }
                }
            }
            else
            {
                try
                {
                    var transferSourcePath = romFilePath;
                    var transferMode = mode;

                    if (TryStagePreMoveChanges(romFilePath, ref destinationFilePath, romFile, platform, out var stagedPath, out tempStagingDir, out tempUnwrapDir, out discCompressionAttempted, localGame))
                    {
                        transferSourcePath = stagedPath;
                        transferMode = TransferMode.Move;
                        stagedPreprocessed = true;
                    }

                    var destLock = DestinationDirectoryLocks.GetOrAdd(
                        Path.GetDirectoryName(destinationFilePath) ?? string.Empty,
                        _ => new object());

                    lock (destLock)
                    {
                        if (stagedPreprocessed && originalRomFilePath.PathEquals(destinationFilePath))
                        {
                            overwriteExistingDestination = true;
                        }
                        else if (stagedPreprocessed &&
                            !originalRomFilePath.PathEquals(destinationFilePath) &&
                            DestinationExists(destinationFilePath))
                        {
                            if (IsIdenticalRomFileOnDisk(transferSourcePath, destinationFilePath))
                            {
                                overwriteExistingDestination = true;
                                _logger.Info("Staged destination '{0}' already exists with an identical ROM; replacing in place instead of creating a duplicate.", destinationFilePath);
                            }
                            else
                            {
                                var originalDestination = destinationFilePath;
                                destinationFilePath = ResolveCollisionFreeDestinationPath(destinationFilePath, originalRomFilePath, romFile, games, localGame);
                                romFile.RelativePath = platform.Path.GetRelativePath(destinationFilePath);
                                if (localGame is not null)
                                {
                                    localGame.FileNameBeforeRename = romFile.RelativePath;
                                }

                                _logger.Info("Staged destination '{0}' already exists for another ROM; disambiguating destination to '{1}' to prevent overwrite.", originalDestination, destinationFilePath);
                            }
                        }

                        _importActivityService?.SetCurrentActivity(mode == TransferMode.Move ? "Moving..." : "Copying...");
                        if (transferSourcePath.PathEquals(destinationFilePath))
                        {
                            _logger.Debug("ROM file is already at its final disambiguated destination: {0}", destinationFilePath);
                        }
                        else if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(transferSourcePath)) && File.Exists(transferSourcePath))
                        {
                            TransferDiscSheetAndTracks(transferSourcePath, destinationFilePath, transferMode, overwriteExistingDestination);
                            if (File.Exists(destinationFilePath))
                            {
                                romFile.Size = new FileInfo(destinationFilePath).Length;
                            }
                        }
                        else
                        {
                            _diskTransferService.TransferFile(transferSourcePath, destinationFilePath, transferMode, overwriteExistingDestination);
                        }
                    }

                    if (stagedPreprocessed &&
                        mode == TransferMode.Move &&
                        !originalRomFilePath.PathEquals(destinationFilePath))
                    {
                        DeleteDiscSourceAndTracks(originalRomFilePath);
                    }
                }
                finally
                {
                    if (!string.IsNullOrWhiteSpace(tempStagingDir) && Directory.Exists(tempStagingDir))
                    {
                        try
                        {
                            Directory.Delete(tempStagingDir, true);
                        }
                        catch (Exception ex)
                        {
                            _logger.Debug(ex, "Unable to clean up temporary staging directory {0}", tempStagingDir);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(tempUnwrapDir) && Directory.Exists(tempUnwrapDir))
                    {
                        try
                        {
                            Directory.Delete(tempUnwrapDir, true);
                        }
                        catch (Exception ex)
                        {
                            _logger.Debug(ex, "Unable to clean up temporary unwrap directory {0}", tempUnwrapDir);
                        }
                    }
                }
            }

            _sidecarSaveService?.RenameAdjacentSaves(originalRomFilePath, destinationFilePath, sidecarMode);

            PostProcessRomFile(ref destinationFilePath, romFile, platform, discCompressionAttempted, localGame, stagedPreprocessed);

            try
            {
                _mediaFileAttributeService.SetFolderLastWriteTime(platform.Path, romFile.DateAdded);

                if (platform.RegionFolder)
                {
                    var regionFolder = Path.GetDirectoryName(destinationFilePath);

                    _mediaFileAttributeService.SetFolderLastWriteTime(regionFolder, romFile.DateAdded);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to set last write time");
            }

            _mediaFileAttributeService.SetFilePermissions(destinationFilePath);

            return romFile;
        }

        public static bool IsPlatformCompressionEnabled(Platform platform)
        {
            var format = platform?.PreferredArchiveFormat?.Trim();
            if (!string.IsNullOrWhiteSpace(format))
            {
                if (format.Equals("none", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("uncompressed", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("disabled", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("false", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (format.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("enabled", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("chd", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("rvz", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("zip", StringComparison.OrdinalIgnoreCase) ||
                    format.Equals("7z", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return true;
        }

        public static bool IsZipCompressibleRom(string ext, Platform platform = null, string filePath = null)
        {
            if (string.IsNullOrWhiteSpace(ext))
            {
                return false;
            }

            if (MediaFileExtensions.ZipCompressibleRomExtensions.Contains(ext))
            {
                return true;
            }

            if (ext.Equals(".bin", StringComparison.OrdinalIgnoreCase))
            {
                if (PlatformCatalogService.IsDiscBasedPlatform(platform?.TitleSlug, platform?.Title))
                {
                    return false;
                }

                var slug = platform?.TitleSlug ?? string.Empty;
                if (slug.Equals("genesis", StringComparison.OrdinalIgnoreCase) ||
                    slug.Equals("atari2600", StringComparison.OrdinalIgnoreCase) ||
                    slug.Equals("atari7800", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(filePath))
                {
                    var dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    {
                        var hasCueOrGdi = Directory.GetFiles(dir)
                            .Any(f =>
                            {
                                var e = Path.GetExtension(f);
                                return e.Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
                                       e.Equals(".gdi", StringComparison.OrdinalIgnoreCase) ||
                                       e.Equals(".ccd", StringComparison.OrdinalIgnoreCase);
                            });

                        if (!hasCueOrGdi)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private bool TryStagePreMoveChanges(
            string sourceFilePath,
            ref string destinationFilePath,
            RomFile romFile,
            Platform platform,
            out string stagedPath,
            out string tempStagingDir,
            out string tempUnwrapDir,
            out bool discCompressionAttempted,
            LocalGame localGame = null)
        {
            stagedPath = null;
            tempStagingDir = null;
            tempUnwrapDir = null;
            discCompressionAttempted = false;

            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                return false;
            }

            var ext = Path.GetExtension(sourceFilePath)?.ToLowerInvariant() ?? string.Empty;
            var shouldCompress = IsPlatformCompressionEnabled(platform);

            try
            {
                if (ArchiveRepackService.IsArchiveExtension(ext) &&
                    ShouldUnwrapArchiveBeforeMove(sourceFilePath, ext, shouldCompress, platform))
                {
                    _importActivityService?.SetCurrentActivity("Extracting...");
                    tempUnwrapDir = Path.Combine(Path.GetTempPath(), "controllarr_unwrap_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tempUnwrapDir);

                    if (ArchiveRepackService.TryUnwrapGameFromArchive(sourceFilePath, tempUnwrapDir, out var unwrappedRomPath, out var unwrappedCompanionTracks))
                    {
                        var innerExt = Path.GetExtension(unwrappedRomPath)?.ToLowerInvariant() ?? string.Empty;
                        if (DiscSheetHelper.IsDiscSheetExtension(innerExt) &&
                            !DiscSheetHelper.TryValidateOrRepairDiscSheet(unwrappedRomPath, out var unwrappedSheetError))
                        {
                            throw new InvalidDataException(unwrappedSheetError);
                        }

                        if (shouldCompress &&
                            unwrappedCompanionTracks.Count == 0 &&
                            IsZipCompressibleRom(innerExt, platform, unwrappedRomPath))
                        {
                            _importActivityService?.SetCurrentActivity("Compressing to ZIP...");
                            tempStagingDir = CreateStagingDirectory(destinationFilePath, platform);
                            var stagedZipPath = Path.Combine(tempStagingDir, Path.ChangeExtension(Path.GetFileName(destinationFilePath), ".zip"));
                            var entryName = Path.ChangeExtension(Path.GetFileName(destinationFilePath), innerExt);

                            CreateSingleRomZip(unwrappedRomPath, stagedZipPath, entryName);

                            if (File.Exists(stagedZipPath) && new FileInfo(stagedZipPath).Length > 0)
                            {
                                stagedPath = stagedZipPath;
                                UpdateRomFileDestination(romFile, platform, ref destinationFilePath, stagedZipPath, ".zip");
                                return true;
                            }
                        }
                        else if (shouldCompress &&
                                 (innerExt == ".cue" || innerExt == ".iso" || innerExt == ".gdi"))
                        {
                            discCompressionAttempted = true;
                            if (TryStageDiscCompression(unwrappedRomPath, romFile, platform, ref tempStagingDir, ref destinationFilePath, out stagedPath, localGame))
                            {
                                return true;
                            }
                        }

                        stagedPath = unwrappedRomPath;
                        UpdateRomFileDestination(romFile, platform, ref destinationFilePath, unwrappedRomPath, innerExt);
                        return true;
                    }
                }

                if (DiscSheetHelper.IsDiscSheetExtension(ext) &&
                    !DiscSheetHelper.TryValidateOrRepairDiscSheet(sourceFilePath, out var sourceSheetError))
                {
                    throw new InvalidDataException(sourceSheetError);
                }

                if (!shouldCompress)
                {
                    return false;
                }

                if (IsZipCompressibleRom(ext, platform, sourceFilePath))
                {
                    _importActivityService?.SetCurrentActivity("Compressing to ZIP...");
                    tempStagingDir = CreateStagingDirectory(destinationFilePath, platform);

                    var stagedZipPath = Path.Combine(tempStagingDir, Path.ChangeExtension(Path.GetFileName(destinationFilePath), ".zip"));
                    var entryName = Path.ChangeExtension(Path.GetFileName(destinationFilePath), ext);

                    CreateSingleRomZip(sourceFilePath, stagedZipPath, entryName);

                    if (File.Exists(stagedZipPath) && new FileInfo(stagedZipPath).Length > 0)
                    {
                        stagedPath = stagedZipPath;
                        UpdateRomFileDestination(romFile, platform, ref destinationFilePath, stagedZipPath, ".zip");
                        return true;
                    }
                }
                else if (ext == ".cue" || ext == ".iso" || ext == ".gdi")
                {
                    discCompressionAttempted = true;
                    if (TryStageDiscCompression(sourceFilePath, romFile, platform, ref tempStagingDir, ref destinationFilePath, out stagedPath, localGame))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is not InvalidDataException)
            {
                _logger.Warn(ex, "Pre-move staging failed for {0}; falling back to transferring original file", sourceFilePath);
                stagedPath = null;
            }

            return false;
        }

        private void TransferDiscSheetAndTracks(string sourceSheetPath, string destinationSheetPath, TransferMode transferMode, bool overwrite = false)
        {
            if (!DiscSheetHelper.TryValidateOrRepairDiscSheet(sourceSheetPath, out var transferSheetError))
            {
                throw new InvalidDataException(transferSheetError);
            }

            var tracks = DiscSheetHelper.ResolveTrackFiles(sourceSheetPath);
            var sourceBaseName = Path.GetFileNameWithoutExtension(sourceSheetPath);
            var destBaseName = Path.GetFileNameWithoutExtension(destinationSheetPath);
            var destDir = Path.GetDirectoryName(destinationSheetPath);
            var sheetExt = Path.GetExtension(sourceSheetPath) ?? string.Empty;

            var shouldRenameTracks = !string.Equals(sourceBaseName, destBaseName, StringComparison.Ordinal);
            var needsRewrite = shouldRenameTracks || DiscSheetHelper.NeedsTrackReferenceRewrite(sourceSheetPath);

            var trackNameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var plannedTransfers = new List<(string SourcePath, string DestPath)>(tracks.Count);

            for (var i = 0; i < tracks.Count; i++)
            {
                var trackPath = tracks[i];
                var destTrackFileName = shouldRenameTracks
                    ? DiscSheetHelper.BuildRenamedTrackFileName(destBaseName, trackPath, i + 1, tracks.Count, sheetExt)
                    : Path.GetFileName(trackPath);

                var destTrackPath = Path.Combine(destDir, destTrackFileName);
                trackNameMap[trackPath] = destTrackFileName;
                plannedTransfers.Add((trackPath, destTrackPath));
            }

            if (!overwrite)
            {
                foreach (var (trackPath, destTrackPath) in plannedTransfers)
                {
                    if (!trackPath.PathEquals(destTrackPath) && DestinationExists(destTrackPath))
                    {
                        throw new IOException($"Destination track file already exists: '{destTrackPath}'");
                    }
                }

                if (!sourceSheetPath.PathEquals(destinationSheetPath) && DestinationExists(destinationSheetPath))
                {
                    throw new IOException($"Destination disc sheet already exists: '{destinationSheetPath}'");
                }
            }

            var willWriteRewrittenSheet = (sheetExt.Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
                                           sheetExt.Equals(".gdi", StringComparison.OrdinalIgnoreCase)) &&
                                          tracks.Count > 0 &&
                                          needsRewrite;

            var rewrittenSheetContent = willWriteRewrittenSheet
                ? DiscSheetHelper.RewriteSheetContent(sourceSheetPath, trackNameMap)
                : null;

            var movedTracks = new List<(string SourcePath, string DestPath)>(plannedTransfers.Count);

            try
            {
                foreach (var (trackPath, destTrackPath) in plannedTransfers)
                {
                    if (!trackPath.PathEquals(destTrackPath))
                    {
                        _diskTransferService.TransferFile(trackPath, destTrackPath, transferMode, overwrite);
                        if (transferMode == TransferMode.Move)
                        {
                            movedTracks.Add((trackPath, destTrackPath));
                        }
                    }
                }

                if (willWriteRewrittenSheet)
                {
                    if (!string.IsNullOrWhiteSpace(destDir) && !Directory.Exists(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }

                    File.WriteAllText(destinationSheetPath, rewrittenSheetContent, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                    if (transferMode == TransferMode.Move &&
                        !sourceSheetPath.PathEquals(destinationSheetPath) &&
                        File.Exists(sourceSheetPath))
                    {
                        File.Delete(sourceSheetPath);
                    }
                }
                else if (!sourceSheetPath.PathEquals(destinationSheetPath))
                {
                    _diskTransferService.TransferFile(sourceSheetPath, destinationSheetPath, transferMode, overwrite);
                }
            }
            catch
            {
                if (transferMode == TransferMode.Move && movedTracks.Count > 0)
                {
                    for (var i = movedTracks.Count - 1; i >= 0; i--)
                    {
                        var (src, dst) = movedTracks[i];
                        try
                        {
                            if (!DestinationExists(src))
                            {
                                _diskTransferService.TransferFile(dst, src, TransferMode.Move, false);
                            }
                        }
                        catch (Exception rollbackEx)
                        {
                            _logger.Warn(rollbackEx, "Failed to roll back moved track '{0}' to '{1}'", dst, src);
                        }
                    }
                }

                throw;
            }
        }

        private static string CreateStagingDirectory(string destinationFilePath, Platform platform)
        {
            var destDir = Path.GetDirectoryName(destinationFilePath);
            if (!string.IsNullOrWhiteSpace(destDir) &&
                (Directory.Exists(destDir) || (!string.IsNullOrWhiteSpace(platform?.Path) && Directory.Exists(platform.Path))))
            {
                try
                {
                    var sameVolumeDir = Path.Combine(destDir, ".controllarr_stage_" + Guid.NewGuid().ToString("N")[..8]);
                    Directory.CreateDirectory(sameVolumeDir);
                    return sameVolumeDir;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    StaticLogger.Trace(ex, "Unable to create same-volume staging directory in {0}", destDir);
                }
            }

            var fallbackDir = Path.Combine(Path.GetTempPath(), "controllarr_stage_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fallbackDir);
            return fallbackDir;
        }

        private static void UpdateRomFileDestination(RomFile romFile, Platform platform, ref string destinationFilePath, string actualFilePath, string newExtension = null)
        {
            destinationFilePath = string.IsNullOrWhiteSpace(newExtension)
                ? actualFilePath
                : Path.ChangeExtension(destinationFilePath, newExtension);

            if (!string.IsNullOrWhiteSpace(platform?.Path))
            {
                romFile.RelativePath = platform.Path.GetRelativePath(destinationFilePath);
            }

            romFile.Size = new FileInfo(actualFilePath).Length;
        }

        private bool TryStageDiscCompression(string sourcePath, RomFile romFile, Platform platform, ref string tempStagingDir, ref string destinationFilePath, out string stagedPath, LocalGame localGame = null)
        {
            stagedPath = null;
            if (_discCompressionService == null)
            {
                return false;
            }

            var platformSlug = platform?.TitleSlug ?? platform?.Title ?? string.Empty;
            if (sourcePath.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var (_, _, predictedFormat, predictedOutput) = _discCompressionService.BuildCompressionCommand(sourcePath, platformSlug);
            if (predictedFormat == DiscCompressionFormat.Unsupported)
            {
                return false;
            }

            _importActivityService?.SetCurrentActivity($"Compressing to {GetDiscFormatLabel(predictedFormat)}...");

            var targetExt = predictedOutput != null && predictedOutput.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase)
                ? ".xiso.iso"
                : Path.GetExtension(predictedOutput);
            if (string.IsNullOrWhiteSpace(targetExt))
            {
                targetExt = ".chd";
            }

            var destFileName = Path.GetFileName(destinationFilePath);
            var stagedFileName = destFileName.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase)
                ? string.Concat(destFileName.AsSpan(0, destFileName.Length - ".xiso.iso".Length), targetExt)
                : Path.ChangeExtension(destFileName, targetExt);

            var destDir = Path.GetDirectoryName(destinationFilePath);
            var predictedFinalDestination = !string.IsNullOrWhiteSpace(destDir)
                ? Path.Combine(destDir, stagedFileName)
                : stagedFileName;

            if (!string.IsNullOrWhiteSpace(predictedFinalDestination) &&
                File.Exists(predictedFinalDestination) &&
                IsIdenticalRomFileOnDisk(sourcePath, predictedFinalDestination))
            {
                _logger.Info("Destination '{0}' already exists with an identical compressed ROM; skipping disc compression.", predictedFinalDestination);
                stagedPath = predictedFinalDestination;
                UpdateRomFileDestination(romFile, platform, ref destinationFilePath, predictedFinalDestination, targetExt);
                RecordProducedChdHash(predictedFinalDestination, romFile, localGame);
                return true;
            }

            if (string.IsNullOrWhiteSpace(tempStagingDir))
            {
                tempStagingDir = CreateStagingDirectory(destinationFilePath, platform);
            }

            var stagedDiscPath = Path.Combine(tempStagingDir, stagedFileName);
            if (_discCompressionService.CompressDisc(sourcePath, platformSlug, out var actualOutput, stagedDiscPath) &&
                !string.IsNullOrWhiteSpace(actualOutput) &&
                File.Exists(actualOutput) &&
                new FileInfo(actualOutput).Length > 0)
            {
                stagedPath = actualOutput;
                var actualExt = actualOutput.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase)
                    ? ".xiso.iso"
                    : Path.GetExtension(actualOutput);
                UpdateRomFileDestination(romFile, platform, ref destinationFilePath, actualOutput, actualExt);
                RecordProducedChdHash(actualOutput, romFile, localGame);
                return true;
            }

            return false;
        }

        private void RecordProducedChdHash(string chdPath, RomFile romFile, LocalGame localGame)
        {
            if (string.IsNullOrWhiteSpace(chdPath) ||
                !string.Equals(Path.GetExtension(chdPath), ".chd", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (ChdHeaderReader.TryReadV5Sha1Hashes(chdPath, out var rawSha1, out var dataSha1))
            {
                var primary = !string.IsNullOrWhiteSpace(dataSha1) ? dataSha1 : rawSha1;
                if (!string.IsNullOrWhiteSpace(primary))
                {
                    if (romFile != null)
                    {
                        romFile.ChdHash = primary;
                    }

                    if (localGame != null)
                    {
                        localGame.ChdHash = primary;
                    }
                }
            }

            if (localGame?.RomHashes != null && localGame.RomHashes.Count > 0)
            {
                _chdCacheService.RecordVerifiedChdHashes(chdPath, localGame.RomHashes);
            }
        }

        public static bool ShouldUnwrapArchiveBeforeMove(string sourceFilePath, string ext, bool shouldCompress, Platform platform = null)
        {
            if (ext == ".7z" || ext == ".rar")
            {
                return true;
            }

            if (ext != ".zip")
            {
                return false;
            }

            if (ArchiveRepackService.IsSplitChipRomZip(sourceFilePath, platform?.TitleSlug))
            {
                return false;
            }

            if (!shouldCompress)
            {
                return true;
            }

            try
            {
                using var archive = ZipFile.OpenRead(sourceFilePath);
                var nonDirEntries = archive.Entries
                    .Where(e => !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\"))
                    .ToList();

                if (nonDirEntries.Count != 1)
                {
                    return true;
                }

                var onlyEntry = nonDirEntries[0];
                var onlyExt = Path.GetExtension(onlyEntry.Name);
                return ArchiveRepackService.IsJunkEntry(onlyEntry.FullName, onlyEntry.Name) ||
                       ArchiveRepackService.IsArchiveExtension(onlyExt) ||
                       onlyEntry.FullName.Contains('/') ||
                       onlyEntry.FullName.Contains('\\') ||
                       !IsZipCompressibleRom(onlyExt, platform);
            }
            catch (InvalidDataException)
            {
                return true;
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to inspect archive {0} before move", sourceFilePath);
                return false;
            }
        }

        private static void CreateSingleRomZip(string sourceRomPath, string stagedZipPath, string entryName)
        {
            using var zipArchive = ZipFile.Open(stagedZipPath, ZipArchiveMode.Create);
            zipArchive.CreateEntryFromFile(sourceRomPath, entryName, CompressionLevel.Optimal);
        }

        private void DeleteDiscSourceAndTracks(string sourceFilePath)
        {
            if (string.IsNullOrWhiteSpace(sourceFilePath))
            {
                return;
            }

            var ext = Path.GetExtension(sourceFilePath)?.ToLowerInvariant() ?? string.Empty;
            var filesToDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sourceFilePath };

            if (DiscSheetHelper.IsDiscSheetExtension(ext) && File.Exists(sourceFilePath))
            {
                try
                {
                    foreach (var trackPath in DiscSheetHelper.ResolveTrackFiles(sourceFilePath))
                    {
                        filesToDelete.Add(trackPath);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to parse disc tracks for cleanup from {0}", sourceFilePath);
                }
            }

            foreach (var file in filesToDelete)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to delete original file after compression: {0}", file);
                }
            }
        }

        public static bool ShouldPostProcessInPlace(string filePath, Platform platform)
        {
            var ext = Path.GetExtension(filePath)?.ToLowerInvariant() ?? string.Empty;
            var shouldCompress = IsPlatformCompressionEnabled(platform);

            if (shouldCompress && IsZipCompressibleRom(ext, platform, filePath))
            {
                return true;
            }

            if (ArchiveRepackService.IsArchiveExtension(ext) &&
                ShouldUnwrapArchiveBeforeMove(filePath, ext, shouldCompress, platform))
            {
                return true;
            }

            if (shouldCompress && (ext == ".cue" || ext == ".iso" || ext == ".gdi"))
            {
                return true;
            }

            return false;
        }

        private void PostProcessRomFile(ref string destinationFilePath, RomFile romFile, Platform platform, bool discCompressionAttempted = false, LocalGame localGame = null, bool stagedPreprocessed = false)
        {
            if (string.IsNullOrWhiteSpace(destinationFilePath))
            {
                return;
            }

            var ext = Path.GetExtension(destinationFilePath)?.ToLowerInvariant() ?? string.Empty;
            var shouldCompress = IsPlatformCompressionEnabled(platform);

            try
            {
                if (ArchiveRepackService.IsArchiveExtension(ext) && File.Exists(destinationFilePath))
                {
                    if (ShouldUnwrapArchiveBeforeMove(destinationFilePath, ext, shouldCompress, platform))
                    {
                        var tempDir = Path.Combine(Path.GetTempPath(), "controllarr_post_" + Guid.NewGuid().ToString("N"));
                        var destDir = Path.GetDirectoryName(destinationFilePath);
                        var destBaseName = Path.GetFileNameWithoutExtension(destinationFilePath);
                        var originalArchivePath = destinationFilePath;

                        try
                        {
                            Directory.CreateDirectory(tempDir);
                            if (!string.IsNullOrWhiteSpace(destDir) &&
                                ArchiveRepackService.TryUnwrapGameFromArchive(originalArchivePath, tempDir, out var unwrappedRomPath, out var companionTracks))
                            {
                                var innerExt = Path.GetExtension(unwrappedRomPath)?.ToLowerInvariant() ?? string.Empty;
                                if (DiscSheetHelper.IsDiscSheetExtension(innerExt) &&
                                    !DiscSheetHelper.TryValidateOrRepairDiscSheet(unwrappedRomPath, out var postSheetError))
                                {
                                    throw new InvalidDataException(postSheetError);
                                }

                                if (shouldCompress &&
                                    companionTracks.Count == 0 &&
                                    IsZipCompressibleRom(innerExt, platform, unwrappedRomPath))
                                {
                                    var finalZipPath = Path.Combine(destDir, destBaseName + ".zip");
                                    var stagedZipPath = Path.Combine(tempDir, destBaseName + ".zip");
                                    CreateSingleRomZip(unwrappedRomPath, stagedZipPath, destBaseName + innerExt);
                                    File.Copy(stagedZipPath, finalZipPath, overwrite: true);
                                    UpdateRomFileDestination(romFile, platform, ref destinationFilePath, finalZipPath);
                                    ext = ".zip";
                                    if (File.Exists(originalArchivePath) && !originalArchivePath.PathEquals(destinationFilePath))
                                    {
                                        File.Delete(originalArchivePath);
                                    }
                                }
                                else if (shouldCompress &&
                                         (innerExt == ".cue" || innerExt == ".iso" || innerExt == ".gdi") &&
                                         _discCompressionService != null)
                                {
                                    discCompressionAttempted = true;
                                    var tempStaging = tempDir;
                                    var compressedTarget = Path.Combine(destDir, destBaseName + ".chd");
                                    if (TryStageDiscCompression(unwrappedRomPath, romFile, platform, ref tempStaging, ref compressedTarget, out var stagedDiscPath, localGame))
                                    {
                                        var finalDiscPath = Path.Combine(destDir, Path.GetFileName(compressedTarget));
                                        _diskTransferService.TransferFile(stagedDiscPath, finalDiscPath, TransferMode.Move, File.Exists(finalDiscPath));
                                        UpdateRomFileDestination(romFile, platform, ref destinationFilePath, finalDiscPath);
                                        ext = Path.GetExtension(destinationFilePath)?.ToLowerInvariant() ?? ext;
                                        if (File.Exists(originalArchivePath) && !originalArchivePath.PathEquals(destinationFilePath))
                                        {
                                            File.Delete(originalArchivePath);
                                        }
                                    }
                                    else
                                    {
                                        var finalUncompressedPath = Path.Combine(destDir, destBaseName + innerExt);
                                        if (DiscSheetHelper.IsDiscSheetExtension(innerExt))
                                        {
                                            TransferDiscSheetAndTracks(unwrappedRomPath, finalUncompressedPath, TransferMode.Move, File.Exists(finalUncompressedPath));
                                        }
                                        else
                                        {
                                            _diskTransferService.TransferFile(unwrappedRomPath, finalUncompressedPath, TransferMode.Move, File.Exists(finalUncompressedPath));
                                        }

                                        UpdateRomFileDestination(romFile, platform, ref destinationFilePath, finalUncompressedPath);
                                        ext = innerExt;
                                        if (File.Exists(originalArchivePath) && !originalArchivePath.PathEquals(destinationFilePath))
                                        {
                                            File.Delete(originalArchivePath);
                                        }
                                    }
                                }
                                else
                                {
                                    var finalUncompressedPath = Path.Combine(destDir, destBaseName + innerExt);
                                    if (DiscSheetHelper.IsDiscSheetExtension(innerExt))
                                    {
                                        TransferDiscSheetAndTracks(unwrappedRomPath, finalUncompressedPath, TransferMode.Move);
                                    }
                                    else
                                    {
                                        _diskTransferService.TransferFile(unwrappedRomPath, finalUncompressedPath, TransferMode.Move, File.Exists(finalUncompressedPath));
                                    }

                                    UpdateRomFileDestination(romFile, platform, ref destinationFilePath, finalUncompressedPath);
                                    ext = innerExt;
                                    if (File.Exists(originalArchivePath) && !originalArchivePath.PathEquals(destinationFilePath))
                                    {
                                        File.Delete(originalArchivePath);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            if (Directory.Exists(tempDir))
                            {
                                try
                                {
                                    Directory.Delete(tempDir, true);
                                }
                                catch (Exception ex)
                                {
                                    _logger.Debug(ex, "Unable to clean up temp post-process folder {0}", tempDir);
                                }
                            }
                        }
                    }
                    else if (shouldCompress && ext == ".zip" && !stagedPreprocessed && _archiveRepackService != null)
                    {
                        _importActivityService?.SetCurrentActivity("Repacking ZIP...");
                        _archiveRepackService.SyncSingleRomEntryName(destinationFilePath);
                        _archiveRepackService.RepackArchive(destinationFilePath);
                        romFile.Size = new FileInfo(destinationFilePath).Length;
                    }
                }
                else if (shouldCompress && File.Exists(destinationFilePath) && IsZipCompressibleRom(ext, platform, destinationFilePath))
                {
                    _importActivityService?.SetCurrentActivity("Compressing to ZIP...");
                    if (ArchiveRepackService.TryCompressFileToZipInPlace(destinationFilePath, out var zipPath, _logger))
                    {
                        UpdateRomFileDestination(romFile, platform, ref destinationFilePath, zipPath);
                        ext = ".zip";
                    }
                }
                else if (shouldCompress && !discCompressionAttempted && _discCompressionService != null && (ext == ".cue" || ext == ".iso" || ext == ".gdi") &&
                         !destinationFilePath.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase))
                {
                    var platformSlug = platform?.TitleSlug ?? platform?.Title ?? string.Empty;
                    var (_, _, predictedFormat, _) = _discCompressionService.BuildCompressionCommand(destinationFilePath, platformSlug);
                    if (predictedFormat != DiscCompressionFormat.Unsupported)
                    {
                        _importActivityService?.SetCurrentActivity($"Compressing to {GetDiscFormatLabel(predictedFormat)}...");
                        var originalSourcePath = destinationFilePath;
                        if (_discCompressionService.CompressDisc(originalSourcePath, platformSlug, out var compressedDiscPath) &&
                            !string.IsNullOrWhiteSpace(compressedDiscPath) &&
                            File.Exists(compressedDiscPath) &&
                            new FileInfo(compressedDiscPath).Length > 0)
                        {
                            DeleteDiscSourceAndTracks(originalSourcePath);
                            var compressedExt = MediaFileExtensions.GetRomExtension(compressedDiscPath);
                            UpdateRomFileDestination(romFile, platform, ref destinationFilePath, compressedDiscPath, compressedExt);
                            RecordProducedChdHash(compressedDiscPath, romFile, localGame);
                            ext = compressedExt?.ToLowerInvariant() ?? ext;
                        }
                    }
                }

                if (_discCompressionService != null && (ext == ".chd" || ext == ".rvz" || ext == ".cue" || ext == ".iso"))
                {
                    var targetDir = Path.GetDirectoryName(destinationFilePath);
                    if (!string.IsNullOrWhiteSpace(targetDir) && Directory.Exists(targetDir))
                    {
                        M3uPlaylistHelper.EnsureM3uPlaylistsForDirectory(targetDir);

                        var targetDirName = Path.GetFileName(targetDir);
                        if (M3uPlaylistHelper.HasDiscSuffix(targetDirName))
                        {
                            var parentDir = Directory.GetParent(targetDir)?.FullName;
                            if (!string.IsNullOrWhiteSpace(parentDir))
                            {
                                M3uPlaylistHelper.EnsureM3uPlaylistsForDirectory(parentDir);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not InvalidDataException)
            {
                _logger.Warn(ex, "Unable to complete ROM post-processing for {0}", destinationFilePath);
            }
        }

        private static string StripDiscSuffix(string fileNameWithoutExtension)
        {
            if (string.IsNullOrWhiteSpace(fileNameWithoutExtension))
            {
                return string.Empty;
            }

            var stripped = DiscSuffixRegex.Replace(fileNameWithoutExtension, string.Empty);
            return Regex.Replace(stripped, @"\s{2,}", " ").Trim();
        }

        private bool DestinationExists(string destinationPath)
        {
            return (_diskProvider != null && _diskProvider.FileExists(destinationPath)) || File.Exists(destinationPath);
        }

        private bool IsIdenticalRomFileOnDisk(string sourcePath, string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) ||
                string.IsNullOrWhiteSpace(destinationPath) ||
                !File.Exists(sourcePath) ||
                !File.Exists(destinationPath))
            {
                return false;
            }

            try
            {
                if (string.Equals(Path.GetExtension(sourcePath), ".chd", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetExtension(destinationPath), ".chd", StringComparison.OrdinalIgnoreCase) &&
                    ChdHeaderReader.TryReadV5Sha1Hashes(sourcePath, out var srcRawSha1, out var srcDataSha1) &&
                    ChdHeaderReader.TryReadV5Sha1Hashes(destinationPath, out var dstRawSha1, out var dstDataSha1))
                {
                    if (!string.IsNullOrWhiteSpace(srcDataSha1) && !string.IsNullOrWhiteSpace(dstDataSha1))
                    {
                        return string.Equals(srcDataSha1, dstDataSha1, StringComparison.OrdinalIgnoreCase);
                    }

                    if (!string.IsNullOrWhiteSpace(srcRawSha1) && !string.IsNullOrWhiteSpace(dstRawSha1))
                    {
                        return string.Equals(srcRawSha1, dstRawSha1, StringComparison.OrdinalIgnoreCase);
                    }
                }

                var sourceInfo = new FileInfo(sourcePath);
                var destinationInfo = new FileInfo(destinationPath);
                var sourceLength = sourceInfo.Length;
                var destinationLength = destinationInfo.Length;
                if (sourceLength <= 0 || sourceLength != destinationLength)
                {
                    return false;
                }

                if (!ArchiveRepackService.IsArchiveExtension(Path.GetExtension(sourcePath)) &&
                    _fileHashCacheService.TryGet(sourcePath, sourceLength, sourceInfo.LastWriteTimeUtc.Ticks, false, out var srcCachedHashes) &&
                    _fileHashCacheService.TryGet(destinationPath, destinationLength, destinationInfo.LastWriteTimeUtc.Ticks, false, out var dstCachedHashes) &&
                    srcCachedHashes.TryGetValue("SHA-1", out var srcCachedSha1) &&
                    dstCachedHashes.TryGetValue("SHA-1", out var dstCachedSha1) &&
                    !string.IsNullOrWhiteSpace(srcCachedSha1) &&
                    !string.IsNullOrWhiteSpace(dstCachedSha1))
                {
                    return string.Equals(srcCachedSha1, dstCachedSha1, StringComparison.OrdinalIgnoreCase);
                }

                const int bufferSize = 1024 * 1024;
                var bufferA = new byte[bufferSize];
                var bufferB = new byte[bufferSize];
                using var sourceStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan);
                using var destStream = new FileStream(destinationPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan);

                while (true)
                {
                    var readA = ReadChunk(sourceStream, bufferA);
                    var readB = ReadChunk(destStream, bufferB);
                    if (readA != readB)
                    {
                        return false;
                    }

                    if (readA == 0)
                    {
                        return true;
                    }

                    if (!bufferA.AsSpan(0, readA).SequenceEqual(bufferB.AsSpan(0, readB)))
                    {
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to compare ROM files {0} and {1}", sourcePath, destinationPath);
                return false;
            }
        }

        private static int ReadChunk(Stream stream, byte[] buffer)
        {
            var totalRead = 0;
            while (totalRead < buffer.Length)
            {
                var read = stream.Read(buffer, totalRead, buffer.Length - totalRead);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
            }

            return totalRead;
        }

        private string ResolveCollisionFreeDestinationPath(
            string destinationFilePath,
            string sourceFilePath,
            RomFile romFile,
            List<Game> games,
            LocalGame localGame)
        {
            return ResolveCollisionFreePath(
                destinationFilePath,
                sourceFilePath,
                romFile,
                games,
                localGame,
                DestinationExists);
        }

        private static readonly HashSet<string> DefaultCollisionVariantLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Retail (v1.0)",
            "Retail",
            "Standard",
            "v1.0",
            "v1.00",
            "v1.0.0",
            "PRG0",
            "Unknown"
        };

        internal static string ResolveCollisionFreePath(
            string destinationFilePath,
            string sourceFilePath,
            RomFile romFile,
            List<Game> games,
            LocalGame localGame,
            Func<string, bool> destinationExists)
        {
            var directory = Path.GetDirectoryName(destinationFilePath) ?? string.Empty;
            var fileNameWithoutExt = MediaFileExtensions.GetRomFileNameWithoutExtension(destinationFilePath);
            var extension = MediaFileExtensions.GetRomExtension(destinationFilePath);

            var candidates = new List<string>();

            var finaleType = games?.FirstOrDefault()?.FinaleType?.Trim();
            if (!string.IsNullOrWhiteSpace(finaleType))
            {
                var seenFinaleParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var filteredParts = new List<string>();
                foreach (var rawPart in finaleType.Split('\u2022', StringSplitOptions.RemoveEmptyEntries))
                {
                    var part = rawPart.Trim();
                    if (part.StartsWith("(", StringComparison.Ordinal) && part.EndsWith(")", StringComparison.Ordinal))
                    {
                        part = part.Substring(1, part.Length - 2).Trim();
                    }

                    if (string.IsNullOrWhiteSpace(part) ||
                        DefaultCollisionVariantLabels.Contains(part) ||
                        fileNameWithoutExt.Contains($"({part})", StringComparison.OrdinalIgnoreCase) ||
                        fileNameWithoutExt.Contains($"[{part}]", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (seenFinaleParts.Add(part))
                    {
                        filteredParts.Add(part);
                    }
                }

                if (filteredParts.Count > 0)
                {
                    candidates.Add(string.Join(" - ", filteredParts));
                }
            }

            if (localGame?.RomHashes != null &&
                localGame.RomHashes.TryGetValue("CRC32", out var crc32) &&
                !string.IsNullOrWhiteSpace(crc32))
            {
                candidates.Add(crc32.Trim().ToUpperInvariant());
            }

            var rawHash = !string.IsNullOrWhiteSpace(localGame?.ReleaseHash)
                ? localGame.ReleaseHash
                : romFile?.ReleaseHash;

            if (!string.IsNullOrWhiteSpace(rawHash))
            {
                var trimmedHash = rawHash.Trim();
                var shortHash = trimmedHash.Length > 8 ? trimmedHash.Substring(0, 8) : trimmedHash;
                candidates.Add(shortHash.ToUpperInvariant());
            }

            var sourceName = Path.GetFileNameWithoutExtension(sourceFilePath) ?? string.Empty;
            var parenMatches = ParentheticalGroupRegex.Matches(sourceName);
            for (var i = parenMatches.Count - 1; i >= 0; i--)
            {
                var tag = parenMatches[i].Groups[1].Value.Trim();
                if (string.IsNullOrWhiteSpace(tag) || PlainRegionOrLanguageTagRegex.IsMatch(tag))
                {
                    continue;
                }

                if (HexCrcTagRegex.IsMatch(tag))
                {
                    candidates.Add(tag.ToUpperInvariant());
                }
                else
                {
                    candidates.Add(tag);
                }
            }

            var triedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawTag in candidates)
            {
                var normalizedTag = rawTag.Replace("\u2022", " - ").Replace("•", " - ");
                var cleanTag = FileNameBuilder.CleanFileName(normalizedTag)?.Trim();
                if (!string.IsNullOrWhiteSpace(cleanTag))
                {
                    while (cleanTag.Contains("  "))
                    {
                        cleanTag = cleanTag.Replace("  ", " ");
                    }
                }

                if (string.IsNullOrWhiteSpace(cleanTag) || !triedTags.Add(cleanTag))
                {
                    continue;
                }

                if (fileNameWithoutExt.Contains($"({cleanTag})", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var candidatePath = Path.Combine(directory, $"{fileNameWithoutExt} ({cleanTag}){extension}");
                if (candidatePath.PathEquals(sourceFilePath) || !destinationExists(candidatePath))
                {
                    return candidatePath;
                }
            }

            for (var index = 2; index <= 1000; index++)
            {
                var numberedPath = Path.Combine(directory, $"{fileNameWithoutExt} ({index}){extension}");
                if (numberedPath.PathEquals(sourceFilePath) || !destinationExists(numberedPath))
                {
                    return numberedPath;
                }
            }

            return destinationFilePath;
        }

        private void EnsureGameFolder(RomFile romFile, LocalGame localGame, string filePath)
        {
            EnsureGameFolder(romFile, localGame.Series, localGame.RegionNumber, filePath);
        }

        private void EnsureGameFolder(RomFile romFile, Platform platform, int regionNumber, string filePath)
        {
            var gameFolder = Path.GetDirectoryName(filePath);
            var regionFolder = _buildFileNames.BuildSeasonPath(platform, regionNumber);
            var platformFolder = platform.Path;
            var rootFolder = _rootFolderService.GetBestRootFolderPath(platformFolder);

            if (rootFolder.IsNullOrWhiteSpace())
            {
                throw new RootFolderNotFoundException($"Root folder was not found, '{platformFolder}' is not a subdirectory of a defined root folder.");
            }

            if (!_diskProvider.FolderExists(rootFolder))
            {
                throw new RootFolderNotFoundException($"Root folder '{rootFolder}' was not found.");
            }

            var changed = false;
            var newEvent = new GameFolderCreatedEvent(platform, romFile);

            if (!_diskProvider.FolderExists(platformFolder))
            {
                CreateFolder(platformFolder);
                newEvent.SeriesFolder = platformFolder;
                changed = true;
            }

            if (platformFolder != regionFolder && !_diskProvider.FolderExists(regionFolder))
            {
                CreateFolder(regionFolder);
                newEvent.RegionFolder = regionFolder;
                changed = true;
            }

            if (regionFolder != gameFolder && !_diskProvider.FolderExists(gameFolder))
            {
                CreateFolder(gameFolder);
                newEvent.EpisodeFolder = gameFolder;
                changed = true;
            }

            if (changed)
            {
                _eventAggregator.PublishEvent(newEvent);
            }
        }

        private void CreateFolder(string directoryName)
        {
            Ensure.That(directoryName, () => directoryName).IsNotNullOrWhiteSpace();

            var parentFolder = new OsPath(directoryName).Directory.FullPath;
            if (!_diskProvider.FolderExists(parentFolder))
            {
                CreateFolder(parentFolder);
            }

            try
            {
                _diskProvider.CreateFolder(directoryName);
            }
            catch (IOException ex)
            {
                _logger.Error(ex, "Unable to create directory: {0}", directoryName);
            }

            _mediaFileAttributeService.SetFolderPermissions(directoryName);
        }

        private static string GetDiscFormatLabel(DiscCompressionFormat format)
        {
            return format switch
            {
                DiscCompressionFormat.ChdCd or DiscCompressionFormat.ChdDvd => "CHD",
                DiscCompressionFormat.Rvz => "RVZ",
                DiscCompressionFormat.Xiso => "XISO",
                _ => "Disc"
            };
        }
    }
}
