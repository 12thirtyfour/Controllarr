using System.IO;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Patching
{
    public enum RomPatchFormat
    {
        Unknown = 0,
        Ips = 1,
        Bps = 2,
        Xdelta = 3
    }

    public class RomPatchRequestModel
    {
        public int? SeriesId { get; set; }
        public int? TargetEpisodeId { get; set; }
        public int? BaseEpisodeFileId { get; set; }
        public string BaseRomPath { get; set; }
        public string PatchFilePath { get; set; }
        public string PatchFileName { get; set; }
        public string PatchBase64Content { get; set; }
        public string OutputTitle { get; set; }
        public string BaseGameTitleHint { get; set; }
        public string ExpectedBaseRomCrc32 { get; set; }
        public string ExpectedBaseRomMd5 { get; set; }
        public string ExpectedBaseRomSha1 { get; set; }
        public bool DownloadIfUnverified { get; set; }
        public bool RequireDatVerification { get; set; }
    }

    public class RomPatchResultModel
    {
        public bool Success { get; set; }
        public bool BaseRomMissing { get; set; }
        public string Message { get; set; }
        public string Format { get; set; }
        public string PlatformTitle { get; set; }
        public string BaseRomName { get; set; }
        public string BaseRomPath { get; set; }
        public string BaseRomCrc32 { get; set; }
        public string ExpectedBaseRomCrc32 { get; set; }
        public bool BaseRomVerified { get; set; }
        public string OutputRomPath { get; set; }
        public string OutputCrc32 { get; set; }
        public string OutputSha1 { get; set; }
        public string OutputSha256 { get; set; }
        public bool VerifiedInCatalog { get; set; }
        public string MatchedCatalogName { get; set; }
        public bool ImportedToLibrary { get; set; }
        public bool AlreadyInLibrary { get; set; }
        public bool DownloadReady { get; set; }
        public string DownloadToken { get; set; }
        public string DownloadFileName { get; set; }
        public int? EpisodeId { get; set; }
        public int? EpisodeFileId { get; set; }
    }

    public class RomPatchInspectResultModel
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string Format { get; set; }
        public string PatchFileName { get; set; }
        public bool HasEmbeddedSourceChecksum { get; set; }
        public string ExpectedSourceCrc32 { get; set; }
        public string ExpectedTargetCrc32 { get; set; }
        public long? ExpectedSourceSize { get; set; }
        public long? ExpectedTargetSize { get; set; }
        public long? MaxPatchEndOffset { get; set; }
        public bool RequiresManualBaseRom { get; set; }
        public int? AutoMatchedSeriesId { get; set; }
        public string AutoMatchedPlatformTitle { get; set; }
        public int? AutoMatchedBaseEpisodeFileId { get; set; }
        public string AutoMatchedBaseRomPath { get; set; }
        public string AutoMatchedBaseRomName { get; set; }
    }

    public interface IRomPatchingService
    {
        bool IsPatchFile(string filePathOrName);
        RomPatchFormat DetectFormat(byte[] patchBytes, string fileName = null);
        byte[] ApplyPatch(byte[] sourceBytes, byte[] patchBytes, RomPatchFormat format = RomPatchFormat.Unknown);
        uint? TryReadBpsSourceCrc32(byte[] patchBytes);
        uint? TryReadBpsTargetCrc32(byte[] patchBytes);
        RomPatchInspectResultModel InspectPatch(RomPatchRequestModel request);
        RomPatchResultModel ApplyPatchToLibrary(RomPatchRequestModel request);
        RomPatchResultModel TryApplyPatchFileForSeries(string patchOrArchivePath, Platform series);
        Stream TryOpenPatchedDownload(string token, out string fileName);
    }
}
