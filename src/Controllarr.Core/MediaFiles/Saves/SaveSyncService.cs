using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;

namespace Controllarr.Core.MediaFiles.Saves
{
    public interface ISaveSyncService
    {
        IReadOnlyList<SaveSyncPresetInfo> GetPresets();
        SaveSyncScanResult ScanSaves(string sourceMountPath, string backupPath, string preset = "generic");
        SaveSyncResult SyncSaves(SaveSyncRequest request);
    }

    public class SaveSyncService : ISaveSyncService
    {
        private static readonly HashSet<string> SaveExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".srm",
            ".sav",
            ".mcr",
            ".mcd",
            ".ps2",
            ".gci",
            ".eep",
            ".fla",
            ".mpk",
            ".sra",
            ".dsv",
            ".brm",
            ".nv"
        };

        private static readonly List<SaveSyncPresetInfo> Presets = new List<SaveSyncPresetInfo>
        {
            new SaveSyncPresetInfo
            {
                Key = "mister",
                Name = "MiSTer FPGA",
                Description = "MiSTer FPGA /saves/{Core} directory layout",
                RelativeSavesRoot = "saves"
            },
            new SaveSyncPresetInfo
            {
                Key = "onionos",
                Name = "OnionOS / GarlicOS",
                Description = "Miyoo Mini / RG35XX /Saves/CurrentProfile/saves directory",
                RelativeSavesRoot = Path.Combine("Saves", "CurrentProfile", "saves")
            },
            new SaveSyncPresetInfo
            {
                Key = "analogue_pocket",
                Name = "Analogue Pocket (openFPGA)",
                Description = "Analogue Pocket /Saves directory",
                RelativeSavesRoot = "Saves"
            },
            new SaveSyncPresetInfo
            {
                Key = "batocera",
                Name = "Batocera / ES-DE",
                Description = "Batocera / ES-DE /saves directory",
                RelativeSavesRoot = "saves"
            },
            new SaveSyncPresetInfo
            {
                Key = "retroarch",
                Name = "RetroArch",
                Description = "RetroArch /saves directory",
                RelativeSavesRoot = "saves"
            },
            new SaveSyncPresetInfo
            {
                Key = "generic",
                Name = "Generic / Direct Saves Folder",
                Description = "Sync directly from the specified source folder without appending a preset subfolder",
                RelativeSavesRoot = string.Empty
            }
        };

        private readonly Logger _logger;

        public SaveSyncService(Logger logger)
        {
            _logger = logger;
        }

        public IReadOnlyList<SaveSyncPresetInfo> GetPresets()
        {
            return Presets;
        }

        public SaveSyncScanResult ScanSaves(string sourceMountPath, string backupPath, string preset = "generic")
        {
            var sourceRoot = ResolveSourceRoot(sourceMountPath, preset);
            var backupRoot = ResolveSafeRoot(backupPath, nameof(backupPath));

            var sourceFiles = EnumerateSaveFiles(sourceRoot);
            var backupFiles = EnumerateSaveFiles(backupRoot);

            var allKeys = new SortedSet<string>(
                sourceFiles.Keys.Concat(backupFiles.Keys),
                StringComparer.OrdinalIgnoreCase);

            var result = new SaveSyncScanResult
            {
                SourceRoot = sourceRoot,
                BackupRoot = backupRoot
            };

            foreach (var key in allKeys)
            {
                sourceFiles.TryGetValue(key, out var srcInfo);
                backupFiles.TryGetValue(key, out var bakInfo);

                var status = DetermineStatus(srcInfo, bakInfo);
                var size = srcInfo?.Length ?? bakInfo?.Length ?? 0L;

                result.TotalCount++;
                result.TotalBytes += size;

                switch (status)
                {
                    case "New":
                        result.NewCount++;
                        break;
                    case "NewerInSource":
                    case "NewerInBackup":
                        result.UpdatedCount++;
                        break;
                    default:
                        result.InSyncCount++;
                        break;
                }

                result.Items.Add(new SaveFileSyncItem
                {
                    RelativePath = key,
                    Size = size,
                    SourceModifiedUtc = srcInfo?.LastWriteTimeUtc,
                    BackupModifiedUtc = bakInfo?.LastWriteTimeUtc,
                    Status = status
                });
            }

            return result;
        }

        public SaveSyncResult SyncSaves(SaveSyncRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var result = new SaveSyncResult();
            var sourceRoot = ResolveSourceRoot(request.SourceMountPath, request.Preset);
            var backupRoot = ResolveSafeRoot(request.BackupPath, nameof(request.BackupPath));

            var sourceFiles = EnumerateSaveFiles(sourceRoot);
            var backupFiles = EnumerateSaveFiles(backupRoot);
            var allKeys = new SortedSet<string>(
                sourceFiles.Keys.Concat(backupFiles.Keys),
                StringComparer.OrdinalIgnoreCase);

            foreach (var key in allKeys)
            {
                try
                {
                    var srcPath = ResolveChildPath(sourceRoot, key);
                    var bakPath = ResolveChildPath(backupRoot, key);
                    sourceFiles.TryGetValue(key, out var srcInfo);
                    backupFiles.TryGetValue(key, out var bakInfo);

                    var status = DetermineStatus(srcInfo, bakInfo);
                    if (status == "InSync")
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    if (request.Direction == SaveSyncDirection.Backup)
                    {
                        if (srcInfo != null && (bakInfo == null || status == "NewerInSource"))
                        {
                            CopyWithOptionalBackup(srcPath, bakPath, srcInfo.LastWriteTimeUtc, request.KeepPreviousBackup, result);
                            result.CopiedToBackupCount++;
                        }
                        else
                        {
                            result.SkippedCount++;
                        }
                    }
                    else if (request.Direction == SaveSyncDirection.Restore)
                    {
                        if (bakInfo != null && (srcInfo == null || status == "NewerInBackup"))
                        {
                            CopyWithOptionalBackup(bakPath, srcPath, bakInfo.LastWriteTimeUtc, request.KeepPreviousBackup, result);
                            result.RestoredToDeviceCount++;
                        }
                        else
                        {
                            result.SkippedCount++;
                        }
                    }
                    else
                    {
                        if (srcInfo != null && (bakInfo == null || status == "NewerInSource"))
                        {
                            CopyWithOptionalBackup(srcPath, bakPath, srcInfo.LastWriteTimeUtc, request.KeepPreviousBackup, result);
                            result.CopiedToBackupCount++;
                        }
                        else if (bakInfo != null && (srcInfo == null || status == "NewerInBackup"))
                        {
                            CopyWithOptionalBackup(bakPath, srcPath, bakInfo.LastWriteTimeUtc, request.KeepPreviousBackup, result);
                            result.RestoredToDeviceCount++;
                        }
                        else
                        {
                            result.SkippedCount++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to sync save file '{0}'", key);
                    result.Errors.Add($"{key}: {ex.Message}");
                }
            }

            return result;
        }

        private static string DetermineStatus(FileInfo srcInfo, FileInfo bakInfo)
        {
            if (srcInfo != null && bakInfo == null)
            {
                return "New";
            }

            if (srcInfo == null && bakInfo != null)
            {
                return "NewerInBackup";
            }

            if (srcInfo == null && bakInfo == null)
            {
                return "InSync";
            }

            var diffSeconds = (srcInfo.LastWriteTimeUtc - bakInfo.LastWriteTimeUtc).TotalSeconds;
            if (diffSeconds > 2.0)
            {
                return "NewerInSource";
            }

            if (diffSeconds < -2.0)
            {
                return "NewerInBackup";
            }

            if (srcInfo.Length != bakInfo.Length)
            {
                return srcInfo.LastWriteTimeUtc >= bakInfo.LastWriteTimeUtc ? "NewerInSource" : "NewerInBackup";
            }

            return "InSync";
        }

        private static void CopyWithOptionalBackup(
            string sourcePath,
            string destinationPath,
            DateTime sourceModifiedUtc,
            bool keepPreviousBackup,
            SaveSyncResult result)
        {
            var destDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrWhiteSpace(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            if (keepPreviousBackup && File.Exists(destinationPath))
            {
                var bakCopyPath = $"{destinationPath}.{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
                File.Copy(destinationPath, bakCopyPath, overwrite: true);
                result.BackedUpPreviousCount++;
            }

            File.Copy(sourcePath, destinationPath, overwrite: true);
            File.SetLastWriteTimeUtc(destinationPath, sourceModifiedUtc);
            result.BytesTransferred += new FileInfo(destinationPath).Length;
        }

        private static Dictionary<string, FileInfo> EnumerateSaveFiles(string rootPath)
        {
            var files = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
            {
                return files;
            }

            foreach (var filePath in Directory.EnumerateFiles(rootPath, "*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(filePath);
                if (!SaveExtensions.Contains(ext))
                {
                    continue;
                }

                var rel = Path.GetRelativePath(rootPath, filePath).Replace('\\', '/');
                files[rel] = new FileInfo(filePath);
            }

            return files;
        }

        private static string ResolveSourceRoot(string sourceMountPath, string presetKey)
        {
            var baseRoot = ResolveSafeRoot(sourceMountPath, nameof(sourceMountPath));
            var preset = Presets.FirstOrDefault(p => string.Equals(p.Key, presetKey, StringComparison.OrdinalIgnoreCase));
            if (preset == null || string.IsNullOrWhiteSpace(preset.RelativeSavesRoot))
            {
                return baseRoot;
            }

            return ResolveChildPath(baseRoot, preset.RelativeSavesRoot);
        }

        private static string ResolveSafeRoot(string path, string paramName)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Contains("..", StringComparison.Ordinal))
            {
                throw new ArgumentException("A valid directory path without '..' segments is required.", paramName);
            }

            return Path.GetFullPath(path);
        }

        private static string ResolveChildPath(string rootPath, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Contains("..", StringComparison.Ordinal))
            {
                throw new ArgumentException("Relative path contains invalid '..' traversal segment.");
            }

            var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath)) + Path.DirectorySeparatorChar;
            var fullChild = Path.GetFullPath(Path.Combine(rootPath, relativePath));
            if (!fullChild.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("Resolved save path escapes configured root directory.");
            }

            return fullChild;
        }
    }
}
