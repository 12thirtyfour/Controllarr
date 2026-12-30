using Controllarr.Core.Configuration;
using Controllarr.Core.MediaFiles;
using Controllarr.Http.REST;

namespace Controllarr.Api.V3.Config
{
    public class MediaManagementConfigResource : RestResource
    {
        private bool _autoUnmonitorPreviouslyDownloadedEpisodes;

        public bool AutoUnmonitorPreviouslyDownloadedEpisodes
        {
            get => _autoUnmonitorPreviouslyDownloadedEpisodes;
            set => _autoUnmonitorPreviouslyDownloadedEpisodes = value;
        }

        public bool AutoUnmonitorPreviouslyDownloadedGames
        {
            get => _autoUnmonitorPreviouslyDownloadedEpisodes;
            set => _autoUnmonitorPreviouslyDownloadedEpisodes = value;
        }

        public string RecycleBin { get; set; }

        public int RecycleBinCleanupDays { get; set; }

        public bool CreateEmptySeriesFolders { get; set; }

        public bool DeleteEmptyFolders { get; set; }

        public RescanAfterRefreshType RescanAfterRefresh { get; set; }

        public bool SetPermissionsLinux { get; set; }

        public string ChmodFolder { get; set; }

        public string ChownGroup { get; set; }

        public bool SkipFreeSpaceCheckWhenGrabbing { get; set; }

        public bool SkipFreeSpaceCheckWhenImporting { get; set; }

        public int MinimumFreeSpaceWhenImporting { get; set; }

        public bool CopyUsingHardlinks { get; set; }

        public bool UseScriptImport { get; set; }

        public string ScriptImportPath { get; set; }

        public bool ImportExtraFiles { get; set; }

        public string ExtraFileExtensions { get; set; }

        public string UserRejectedExtensions { get; set; }

        public PlatformPackUpgradeType SeasonPackUpgrade { get; set; }

        public double SeasonPackUpgradeThreshold { get; set; }

        public bool AutoDownloadRequiredBios { get; set; }

        public string GitHubToken { get; set; }
    }

    public static class MediaManagementConfigResourceMapper
    {
        public static MediaManagementConfigResource ToResource(IConfigService model)
        {
            return new MediaManagementConfigResource
            {
                AutoUnmonitorPreviouslyDownloadedEpisodes = model.AutoUnmonitorPreviouslyDownloadedGames,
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
                AutoDownloadRequiredBios = model.AutoDownloadRequiredBios,
                GitHubToken = model.GitHubToken
            };
        }
    }
}
