using System.Collections.Generic;

namespace Controllarr.Core.MediaFiles.Export
{
    public enum SdCardDeviceProfile
    {
        OnionOS = 0,
        AnaloguePocket = 1,
        EverDrive = 2,
        FXPakPro = 3,
        EZFlash = 4,
        R4 = 5,
        MiSTer = 6,
        RetroArch = 7,
        Batocera = 8,
        EmulationStation = 9,
        GarlicOS = 10,
        ArkOS = 11,
        TwilightMenu = 12,
        SwissGameCube = 13,
        XStation = 14,
        Fenrir = 15,
        GDEMU = 16
    }

    public enum SdCardFormatTransformation
    {
        CopyAsIs = 0,
        ZipSingleRom = 1,
        ExtractZipToRawRom = 2,
        CompressDiscToChd = 3,
        CompressDiscToRvz = 4,
        ConvertChdToCueBin = 5,
        ConvertRvzToIso = 6
    }

    public class SdCardProfileDescriptor
    {
        public SdCardDeviceProfile Profile { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string PathTemplate { get; set; }
        public bool UsesFat32AlphabeticalBuckets { get; set; }
        public bool SupportsZipPerRom { get; set; }
        public bool SupportsChdForOpticalDiscs { get; set; }
        public bool SupportsRvzForGameCubeWii { get; set; }
        public string OptimizationOptionLabel { get; set; } = "To save room, compress or convert files to optimal formats for target device";
    }

    public class SdCardExportItem
    {
        public string SourceFilePath { get; set; }
        public string PlatformFolder { get; set; }
        public string RegionFolder { get; set; }
        public string GameTitle { get; set; }
        public string InnerRomExtensionHint { get; set; }
        public bool IsBios { get; set; }
        public string CanonicalBiosFileName { get; set; }
    }

    public class SdCardExportPlan
    {
        public SdCardFormatTransformation Transformation { get; set; }
        public string RelativeDestinationPath { get; set; }
    }

    public class SdCardExportResult
    {
        public SdCardDeviceProfile Profile { get; set; }
        public string TargetMountPath { get; set; }
        public bool OptimizeFormatsForDevice { get; set; }
        public int ExportedCount { get; set; }
        public int ExportedMediaAssetCount { get; set; }
        public int ExportedSaveCount { get; set; }
        public int ConvertedSaveCount { get; set; }
        public List<string> DestinationPaths { get; set; } = new List<string>();
        public List<string> ExportedMediaPaths { get; set; } = new List<string>();
        public List<string> ExportedSavePaths { get; set; } = new List<string>();
        public List<SdCardFormatTransformation> AppliedTransformations { get; set; } = new List<SdCardFormatTransformation>();
    }

    public interface ISdCardExporterService
    {
        IReadOnlyList<SdCardProfileDescriptor> GetSupportedProfiles();
        string BuildDeviceRelativePath(SdCardDeviceProfile profile, string platformFolder, string gameTitle, string fileName, string regionFolder = null);
        string BuildDeviceBiosRelativePath(SdCardDeviceProfile profile, string platformFolder, string biosFileName);
        string BuildDeviceSaveRelativePath(SdCardDeviceProfile profile, string platformFolder, string gameTitle, string targetSaveFileName);
        bool ExportConvertedSave(
            SdCardDeviceProfile profile,
            string targetMountPath,
            string platformFolder,
            string platformSlug,
            string gameTitle,
            string sourceSavePath,
            bool overwrite,
            Saves.ISaveFileConverterService converter,
            SdCardExportResult result,
            HashSet<string> exportedTargets);
        SdCardExportPlan ResolveExportPlan(
            SdCardDeviceProfile profile,
            string platformFolder,
            string gameTitle,
            string sourceFileName,
            bool optimizeFormatsForDevice = false,
            string innerRomExtensionHint = null,
            string regionFolder = null);
        SdCardExportResult ExportToSdCard(
            SdCardDeviceProfile profile,
            string targetMountPath,
            IEnumerable<SdCardExportItem> items,
            bool overwrite = false,
            bool optimizeFormatsForDevice = false);
        SdCardExportResult ExportToSdCard(
            SdCardDeviceProfile profile,
            string targetMountPath,
            IEnumerable<SdCardExportItem> items,
            bool overwrite,
            bool useCartridgeCompression,
            bool useDiscCompression);
        bool IsPlatformSupportedByProfile(SdCardDeviceProfile profile, string platformSlug, string platformTitle = null);
    }
}
