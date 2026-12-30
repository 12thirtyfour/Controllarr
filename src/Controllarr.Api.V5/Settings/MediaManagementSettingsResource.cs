using Controllarr.Core.Configuration;
using Controllarr.Core.MediaFiles;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.Settings;

public class MediaManagementSettingsResource : RestResource
{
    public bool AutoUnmonitorPreviouslyDownloadedGames { get; set; }

    public string? RecycleBin { get; set; }

    public int? RecycleBinCleanupDays { get; set; }

    public bool CreateEmptySeriesFolders { get; set; }

    public bool DeleteEmptyFolders { get; set; }

    public RescanAfterRefreshType RescanAfterRefresh { get; set; }

    public bool SetPermissionsLinux { get; set; }

    public string? ChmodFolder { get; set; }

    public string? ChownGroup { get; set; }

    public bool SkipFreeSpaceCheckWhenGrabbing { get; set; }

    public bool SkipFreeSpaceCheckWhenImporting { get; set; }

    public int? MinimumFreeSpaceWhenImporting { get; set; }

    public bool CopyUsingHardlinks { get; set; }

    public bool UseScriptImport { get; set; }

    public string? ScriptImportPath { get; set; }

    public bool ImportExtraFiles { get; set; }

    public string? ExtraFileExtensions { get; set; }

    public string? UserRejectedExtensions { get; set; }

    public PlatformPackUpgradeType SeasonPackUpgrade { get; set; }

    public double? SeasonPackUpgradeThreshold { get; set; }

    public bool ExtractFullSetCompletely { get; set; }

    public bool AutoCompressDiscsToChd { get; set; }

    public bool DeleteOriginalAfterConversion { get; set; }

    public bool RequireUserConfirmationForBatchConversions { get; set; }

    public string? CartridgeArchiveFormat { get; set; }

    public string? DiscArchiveFormat { get; set; }

    public string? ChdmanPath { get; set; }

    public string? DolphinToolPath { get; set; }

    public string? UnverifiedRomPolicy { get; set; }

    public bool AutoDownloadRequiredBios { get; set; }

    public string? HiddenRegions { get; set; }

    public string? CollectionPreferencesJson { get; set; }

    public string? GitHubToken { get; set; }
}

public static class MediaManagementConfigResourceMapper
{
    public static MediaManagementSettingsResource ToResource(IConfigService model)
    {
        return new MediaManagementSettingsResource
        {
            AutoUnmonitorPreviouslyDownloadedGames = model.AutoUnmonitorPreviouslyDownloadedGames,
            RecycleBin = model.RecycleBin,
            RecycleBinCleanupDays = model.RecycleBinCleanupDays,
            CreateEmptySeriesFolders = model.CreateEmptySeriesFolders,
            DeleteEmptyFolders = model.DeleteEmptyFolders,
            RescanAfterRefresh = model.RescanAfterRefresh,

            SetPermissionsLinux = model.SetPermissionsLinux,
            ChmodFolder = model.ChmodFolder,
            ChownGroup = model.ChownGroup,

            SkipFreeSpaceCheckWhenImporting = model.SkipFreeSpaceCheckWhenImporting,
            SkipFreeSpaceCheckWhenGrabbing = model.SkipFreeSpaceCheckWhenGrabbing,
            MinimumFreeSpaceWhenImporting = model.MinimumFreeSpaceWhenImporting,
            CopyUsingHardlinks = model.CopyUsingHardlinks,
            UseScriptImport = model.UseScriptImport,
            ScriptImportPath = model.ScriptImportPath,
            ImportExtraFiles = model.ImportExtraFiles,
            ExtraFileExtensions = model.ExtraFileExtensions,
            UserRejectedExtensions = model.UserRejectedExtensions,
            SeasonPackUpgrade = model.SeasonPackUpgrade,
            SeasonPackUpgradeThreshold = model.SeasonPackUpgradeThreshold,
            ExtractFullSetCompletely = model.ExtractFullSetCompletely,
            AutoCompressDiscsToChd = model.AutoCompressDiscsToChd,
            DeleteOriginalAfterConversion = model.DeleteOriginalAfterConversion,
            RequireUserConfirmationForBatchConversions = model.RequireUserConfirmationForBatchConversions,
            CartridgeArchiveFormat = model.CartridgeArchiveFormat,
            DiscArchiveFormat = model.DiscArchiveFormat,
            ChdmanPath = model.ChdmanPath,
            DolphinToolPath = model.DolphinToolPath,
            UnverifiedRomPolicy = model.UnverifiedRomPolicy,
            AutoDownloadRequiredBios = model.AutoDownloadRequiredBios,
            HiddenRegions = model.HiddenRegions,
            CollectionPreferencesJson = model.CollectionPreferencesJson,
            GitHubToken = model.GitHubToken
        };
    }
}
