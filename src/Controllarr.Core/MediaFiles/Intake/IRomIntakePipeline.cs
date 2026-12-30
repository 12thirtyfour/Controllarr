using System.Collections.Generic;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Intake
{
    public interface IRomIntakePipeline
    {
        RomIntakeCandidate IdentifyFile(string filePath, RomIntakeContext context = null);
        RomIntakeScanResult ScanPath(string path, RomIntakeScanOptions options = null);
        RomIntakeScanResult ScanPathStreaming(string path, RomIntakeScanOptions options = null, RomIntakeContext sharedContext = null);
        Platform IdentifyPlatformForPath(string path);
        DiscVerificationResult TryDecompressAndVerifyDisc(string filePath, Platform preferredPlatform = null);
        RomFile FindMatchingLibraryFile(string filePath, long fileSize, Dictionary<string, string> hashes, bool allowDiskBackfill = true, Dictionary<int, List<RomFile>> libraryFilesByPlatformCache = null);
        RomIntakeCommitResult CommitLibraryCandidate(RomIntakeCandidate candidate, Platform targetPlatform, RomIntakeCommitMode mode, DownloadClientItem downloadClientItem = null);
        RomIntakeCommitResult CommitLibraryCandidate(RomIntakeCandidate candidate, Platform targetPlatform, RomIntakeCommitMode mode, DownloadClientItem downloadClientItem, RomIntakeContext batchContext);
        void EnrichLocalGame(LocalGame localGame);
        void EnrichLocalGame(LocalGame localGame, RomIntakeContext batchContext);
        void PrecomputeHashes(IReadOnlyList<string> filePaths, Platform series);
    }
}
