using Controllarr.Http.REST;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Qualities;

namespace Controllarr.Api.V5.Settings;

public class MediaManagementSettingsResource : RestResource
{
    public bool AutoUnmonitorPreviouslyDownloadedGames { get; set; }

    public string? RecycleBin { get; set; }

    public int? RecycleBinCleanupDays { get; set; }

    public ProperDownloadTypes DownloadPropersAndRepacks { get; set; }

    public bool CreateEmptySeriesFolders { get; set; }

    public bool DeleteEmptyFolders { get; set; }

    public FileDateType FileDate { get; set; }

    public RescanAfterRefreshType RescanAfterRefresh { get; set; }

    public bool SetPermissionsLinux { get; set; }

    public string? ChmodFolder { get; set; }

    public string? ChownGroup { get; set; }

    public GameTitleRequiredType GameTitleRequired { get; set; }

    public bool SkipFreeSpaceCheckWhenGrabbing { get; set; }

    public bool SkipFreeSpaceCheckWhenImporting { get; set; }

    public int? MinimumFreeSpaceWhenImporting { get; set; }

    public bool CopyUsingHardlinks { get; set; }

    public bool UseScriptImport { get; set; }

    public string? ScriptImportPath { get; set; }

    public bool ImportExtraFiles { get; set; }

    public string? ExtraFileExtensions { get; set; }

    public bool EnableMediaInfo { get; set; }

    public string? UserRejectedExtensions { get; set; }

    public PlatformPackUpgradeType SeasonPackUpgrade { get; set; }

    public double? SeasonPackUpgradeThreshold { get; set; }

    public bool ExtractFullSetCompletely { get; set; }

    public bool AutoCompressDiscsToChd { get; set; }

    public bool DeleteOriginalAfterConversion { get; set; }

    public bool RequireUserConfirmationForBatchConversions { get; set; }

    public bool AutoDownloadRequiredBios { get; set; }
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
            DownloadPropersAndRepacks = model.DownloadPropersAndRepacks,
            CreateEmptySeriesFolders = model.CreateEmptySeriesFolders,
            DeleteEmptyFolders = model.DeleteEmptyFolders,
            FileDate = model.FileDate,
            RescanAfterRefresh = model.RescanAfterRefresh,

            SetPermissionsLinux = model.SetPermissionsLinux,
            ChmodFolder = model.ChmodFolder,
            ChownGroup = model.ChownGroup,

            GameTitleRequired = model.GameTitleRequired,
            SkipFreeSpaceCheckWhenImporting = model.SkipFreeSpaceCheckWhenImporting,
            SkipFreeSpaceCheckWhenGrabbing = model.SkipFreeSpaceCheckWhenGrabbing,
            MinimumFreeSpaceWhenImporting = model.MinimumFreeSpaceWhenImporting,
            CopyUsingHardlinks = model.CopyUsingHardlinks,
            UseScriptImport = model.UseScriptImport,
            ScriptImportPath = model.ScriptImportPath,
            ImportExtraFiles = model.ImportExtraFiles,
            ExtraFileExtensions = model.ExtraFileExtensions,
            EnableMediaInfo = model.EnableMediaInfo,
            UserRejectedExtensions = model.UserRejectedExtensions,
            SeasonPackUpgrade = model.SeasonPackUpgrade,
            SeasonPackUpgradeThreshold = model.SeasonPackUpgradeThreshold,
            ExtractFullSetCompletely = model.ExtractFullSetCompletely,
            AutoCompressDiscsToChd = model.AutoCompressDiscsToChd,
            DeleteOriginalAfterConversion = model.DeleteOriginalAfterConversion,
            RequireUserConfirmationForBatchConversions = model.RequireUserConfirmationForBatchConversions,
            AutoDownloadRequiredBios = model.AutoDownloadRequiredBios
        };
    }
}
