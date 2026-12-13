using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NLog;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Http.Proxy;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Security;

namespace NzbDrone.Core.Configuration
{
    public enum ConfigKey
    {
        DownloadedEpisodesFolder
    }

    public class ConfigService : IConfigService
    {
        private readonly IConfigRepository _repository;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;
        private static Dictionary<string, string> _cache;

        public ConfigService(IConfigRepository repository, IEventAggregator eventAggregator, Logger logger)
        {
            _repository = repository;
            _eventAggregator = eventAggregator;
            _logger = logger;
            _cache = new Dictionary<string, string>();
        }

        private Dictionary<string, object> AllWithDefaults()
        {
            var dict = new Dictionary<string, object>(StringComparer.InvariantCultureIgnoreCase);

            var type = GetType();
            var properties = type.GetProperties();

            foreach (var propertyInfo in properties)
            {
                var value = propertyInfo.GetValue(this, null);
                dict.Add(propertyInfo.Name, value);
            }

            return dict;
        }

        public void SaveConfigDictionary(Dictionary<string, object> configValues)
        {
            var allWithDefaults = AllWithDefaults();
            var hasUpdated = false;

            foreach (var configValue in configValues)
            {
                allWithDefaults.TryGetValue(configValue.Key, out var currentValue);
                if (currentValue == null || configValue.Value == null)
                {
                    continue;
                }

                var equal = configValue.Value.ToString().Equals(currentValue.ToString());

                if (!equal)
                {
                    hasUpdated = true;
                    SetValue(configValue.Key, configValue.Value.ToString());
                }
            }

            if (hasUpdated)
            {
                _eventAggregator.PublishEvent(new ConfigSavedEvent());
            }
        }

        public bool IsDefined(string key)
        {
            return _repository.Get(key.ToLower()) != null;
        }

        public bool AutoUnmonitorPreviouslyDownloadedGames
        {
            get { return GetValueBoolean("AutoUnmonitorPreviouslyDownloadedGames"); }
            set { SetValue("AutoUnmonitorPreviouslyDownloadedGames", value); }
        }

        public int Retention
        {
            get { return GetValueInt("Retention", 0); }
            set { SetValue("Retention", value); }
        }

        public string RecycleBin
        {
            get { return GetValue("RecycleBin", string.Empty); }
            set { SetValue("RecycleBin", value); }
        }

        public int RecycleBinCleanupDays
        {
            get { return GetValueInt("RecycleBinCleanupDays", 7); }
            set { SetValue("RecycleBinCleanupDays", value); }
        }

        public int RssSyncInterval
        {
            get { return GetValueInt("RssSyncInterval", 15); }

            set { SetValue("RssSyncInterval", value); }
        }

        public int MaximumSize
        {
            get { return GetValueInt("MaximumSize", 0); }
            set { SetValue("MaximumSize", value); }
        }

        public int MinimumAge
        {
            get { return GetValueInt("MinimumAge", 0); }

            set { SetValue("MinimumAge", value); }
        }

        public ProperDownloadTypes DownloadPropersAndRepacks
        {
            get { return GetValueEnum("DownloadPropersAndRepacks", ProperDownloadTypes.PreferAndUpgrade); }

            set { SetValue("DownloadPropersAndRepacks", value); }
        }

        public bool EnableCompletedDownloadHandling
        {
            get { return GetValueBoolean("EnableCompletedDownloadHandling", true); }

            set { SetValue("EnableCompletedDownloadHandling", value); }
        }

        public int MaxConcurrentImports
        {
            get { return Math.Clamp(GetValueInt("MaxConcurrentImports", 2), 1, 8); }

            set { SetValue("MaxConcurrentImports", Math.Clamp(value, 1, 8)); }
        }

        public bool AutoRedownloadFailed
        {
            get { return GetValueBoolean("AutoRedownloadFailed", true); }

            set { SetValue("AutoRedownloadFailed", value); }
        }

        public bool AutoRedownloadFailedFromInteractiveSearch
        {
            get { return GetValueBoolean("AutoRedownloadFailedFromInteractiveSearch", true); }

            set { SetValue("AutoRedownloadFailedFromInteractiveSearch", value); }
        }

        public bool CreateEmptySeriesFolders
        {
            get { return GetValueBoolean("CreateEmptySeriesFolders", false); }

            set { SetValue("CreateEmptySeriesFolders", value); }
        }

        public bool DeleteEmptyFolders
        {
            get { return GetValueBoolean("DeleteEmptyFolders", false); }

            set { SetValue("DeleteEmptyFolders", value); }
        }

        public FileDateType FileDate
        {
            get { return GetValueEnum("FileDate", FileDateType.None); }

            set { SetValue("FileDate", value); }
        }

        public string DownloadClientWorkingFolders
        {
            get { return GetValue("DownloadClientWorkingFolders", "_UNPACK_|_FAILED_"); }
            set { SetValue("DownloadClientWorkingFolders", value); }
        }

        public int DownloadClientHistoryLimit
        {
            get { return GetValueInt("DownloadClientHistoryLimit", 60); }

            set { SetValue("DownloadClientHistoryLimit", value); }
        }

        public bool SkipFreeSpaceCheckWhenGrabbing
        {
            get { return GetValueBoolean("SkipFreeSpaceCheckWhenGrabbing", false); }

            set { SetValue("SkipFreeSpaceCheckWhenGrabbing", value); }
        }

        public bool SkipFreeSpaceCheckWhenImporting
        {
            get { return GetValueBoolean("SkipFreeSpaceCheckWhenImporting", false); }

            set { SetValue("SkipFreeSpaceCheckWhenImporting", value); }
        }

        public int MinimumFreeSpaceWhenImporting
        {
            get { return GetValueInt("MinimumFreeSpaceWhenImporting", 100); }

            set { SetValue("MinimumFreeSpaceWhenImporting", value); }
        }

        public bool CopyUsingHardlinks
        {
            get { return GetValueBoolean("CopyUsingHardlinks", true); }

            set { SetValue("CopyUsingHardlinks", value); }
        }

        public bool EnableMediaInfo
        {
            get { return GetValueBoolean("EnableMediaInfo", true); }

            set { SetValue("EnableMediaInfo", value); }
        }

        public bool UseScriptImport
        {
            get { return GetValueBoolean("UseScriptImport", false); }

            set { SetValue("UseScriptImport", value); }
        }

        public string ScriptImportPath
        {
            get { return GetValue("ScriptImportPath"); }

            set { SetValue("ScriptImportPath", value); }
        }

        public bool ImportExtraFiles
        {
            get { return GetValueBoolean("ImportExtraFiles", false); }

            set { SetValue("ImportExtraFiles", value); }
        }

        public string ExtraFileExtensions
        {
            get { return GetValue("ExtraFileExtensions", "srt"); }

            set { SetValue("ExtraFileExtensions", value); }
        }

        public RescanAfterRefreshType RescanAfterRefresh
        {
            get { return GetValueEnum("RescanAfterRefresh", RescanAfterRefreshType.Always); }

            set { SetValue("RescanAfterRefresh", value); }
        }

        public GameTitleRequiredType GameTitleRequired
        {
            get { return GetValueEnum("GameTitleRequired", GameTitleRequiredType.Always); }

            set { SetValue("GameTitleRequired", value); }
        }

        public string UserRejectedExtensions
        {
            get { return GetValue("UserRejectedExtensions", string.Empty); }
            set { SetValue("UserRejectedExtensions", value); }
        }

        public PlatformPackUpgradeType SeasonPackUpgrade
        {
            get { return GetValueEnum("SeasonPackUpgrade", PlatformPackUpgradeType.All); }
            set { SetValue("SeasonPackUpgrade", value); }
        }

        public double SeasonPackUpgradeThreshold
        {
            get { return GetValueDouble("SeasonPackUpgradeThreshold", 100.0); }
            set { SetValue("SeasonPackUpgradeThreshold", value); }
        }

        public bool ExtractFullSetCompletely
        {
            get { return GetValueBoolean("ExtractFullSetCompletely", false); }
            set { SetValue("ExtractFullSetCompletely", value); }
        }

        public bool AutoCompressDiscsToChd
        {
            get { return GetValueBoolean("AutoCompressDiscsToChd", false); }
            set { SetValue("AutoCompressDiscsToChd", value); }
        }

        public bool DeleteOriginalAfterConversion
        {
            get { return GetValueBoolean("DeleteOriginalAfterConversion", false); }
            set { SetValue("DeleteOriginalAfterConversion", value); }
        }

        public bool RequireUserConfirmationForBatchConversions
        {
            get { return GetValueBoolean("RequireUserConfirmationForBatchConversions", true); }
            set { SetValue("RequireUserConfirmationForBatchConversions", value); }
        }

        public bool SetPermissionsLinux
        {
            get { return GetValueBoolean("SetPermissionsLinux", false); }

            set { SetValue("SetPermissionsLinux", value); }
        }

        public string ChmodFolder
        {
            get { return GetValue("ChmodFolder", "755"); }

            set { SetValue("ChmodFolder", value); }
        }

        public string ChownGroup
        {
            get { return GetValue("ChownGroup", ""); }

            set { SetValue("ChownGroup", value); }
        }

        public ListSyncLevelType ListSyncLevel
        {
            get { return GetValueEnum("ListSyncLevel", ListSyncLevelType.Disabled); }
            set { SetValue("ListSyncLevel", value); }
        }

        public int ListSyncTag
        {
            get { return GetValueInt("ListSyncTag"); }
            set { SetValue("ListSyncTag", value); }
        }

        public int FirstDayOfWeek
        {
            get { return GetValueInt("FirstDayOfWeek", (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek); }

            set { SetValue("FirstDayOfWeek", value); }
        }

        public string CalendarWeekColumnHeader
        {
            get { return GetValue("CalendarWeekColumnHeader", "ddd M/D"); }

            set { SetValue("CalendarWeekColumnHeader", value); }
        }

        public string ShortDateFormat
        {
            get { return GetValue("ShortDateFormat", "MMM D YYYY"); }

            set { SetValue("ShortDateFormat", value); }
        }

        public string LongDateFormat
        {
            get { return GetValue("LongDateFormat", "dddd, MMMM D YYYY"); }

            set { SetValue("LongDateFormat", value); }
        }

        public string TimeFormat
        {
            get { return GetValue("TimeFormat", "h(:mm)a"); }

            set { SetValue("TimeFormat", value); }
        }

        public string TimeZone
        {
            get { return GetValue("TimeZone", ""); }

            set { SetValue("TimeZone", value); }
        }

        public bool ShowRelativeDates
        {
            get { return GetValueBoolean("ShowRelativeDates", true); }

            set { SetValue("ShowRelativeDates", value); }
        }

        public bool EnableColorImpairedMode
        {
            get { return GetValueBoolean("EnableColorImpairedMode", false); }

            set { SetValue("EnableColorImpairedMode", value); }
        }

        public string ConsoleRegion
        {
            get { return GetValue("ConsoleRegion", "US"); }

            set { SetValue("ConsoleRegion", value); }
        }

        public bool AutoDownloadRequiredBios
        {
            get { return GetValueBoolean("AutoDownloadRequiredBios", false); }

            set { SetValue("AutoDownloadRequiredBios", value); }
        }

        public bool SetupWizardCompleted
        {
            get { return GetValueBoolean("SetupWizardCompleted", false); }

            set { SetValue("SetupWizardCompleted", value); }
        }

        public int UILanguage
        {
            get { return GetValueInt("UILanguage", (int)Language.English); }

            set { SetValue("UILanguage", value); }
        }

        public int PreferredMetadataLanguage
        {
            get { return GetValueInt("PreferredMetadataLanguage", (int)Language.English); }

            set { SetValue("PreferredMetadataLanguage", value); }
        }

        public bool CleanupMetadataImages
        {
            get { return GetValueBoolean("CleanupMetadataImages", true); }

            set { SetValue("CleanupMetadataImages", value); }
        }

        public string PlexClientIdentifier => GetValue("PlexClientIdentifier", Guid.NewGuid().ToString(), true);

        public string RijndaelPassphrase => GetValue("RijndaelPassphrase", Guid.NewGuid().ToString(), true);

        public string HmacPassphrase => GetValue("HmacPassphrase", Guid.NewGuid().ToString(), true);

        public string RijndaelSalt => GetValue("RijndaelSalt", Guid.NewGuid().ToString(), true);

        public string HmacSalt => GetValue("HmacSalt", Guid.NewGuid().ToString(), true);

        public bool ProxyEnabled => GetValueBoolean("ProxyEnabled", false);

        public ProxyType ProxyType => GetValueEnum<ProxyType>("ProxyType", ProxyType.Http);

        public string ProxyHostname => GetValue("ProxyHostname", string.Empty);

        public int ProxyPort => GetValueInt("ProxyPort", 8080);

        public string ProxyUsername => GetValue("ProxyUsername", string.Empty);

        public string ProxyPassword => GetValue("ProxyPassword", string.Empty);

        public string ProxyBypassFilter => GetValue("ProxyBypassFilter", string.Empty);

        public bool ProxyBypassLocalAddresses => GetValueBoolean("ProxyBypassLocalAddresses", true);

        public string BackupFolder => GetValue("BackupFolder", "Backups");

        public int BackupInterval => GetValueInt("BackupInterval", 7);

        public int BackupRetention => GetValueInt("BackupRetention", 28);

        // IGDB
        public string IgdbClientId
        {
            get { return GetValue("IgdbClientId", string.Empty); }
            set { SetValue("IgdbClientId", value); }
        }

        public string IgdbClientSecret
        {
            get { return GetValue("IgdbClientSecret", string.Empty); }
            set { SetValue("IgdbClientSecret", value); }
        }

        public bool EnableNoIntroLibretro
        {
            get { return GetValueBoolean("EnableNoIntroLibretro", true); }
            set { SetValue("EnableNoIntroLibretro", value); }
        }

        public bool EnableHtgdbSmdb
        {
            get { return GetValueBoolean("EnableHtgdbSmdb", true); }
            set { SetValue("EnableHtgdbSmdb", value); }
        }

        public bool EnableLaunchBox
        {
            get { return GetValueBoolean("EnableLaunchBox", true); }
            set { SetValue("EnableLaunchBox", value); }
        }

        public bool EnableIgdb
        {
            get { return GetValueBoolean("EnableIgdb", false); }
            set { SetValue("EnableIgdb", value); }
        }

        public bool EnableScreenScraper
        {
            get { return GetValueBoolean("EnableScreenScraper", false); }
            set { SetValue("EnableScreenScraper", value); }
        }

        public string ScreenScraperUsername
        {
            get { return GetValue("ScreenScraperUsername", string.Empty); }
            set { SetValue("ScreenScraperUsername", value); }
        }

        public string ScreenScraperPassword
        {
            get { return GetValue("ScreenScraperPassword", string.Empty); }
            set { SetValue("ScreenScraperPassword", value); }
        }

        public bool EnableTheGamesDb
        {
            get { return GetValueBoolean("EnableTheGamesDb", false); }
            set { SetValue("EnableTheGamesDb", value); }
        }

        public string TheGamesDbApiKey
        {
            get { return GetValue("TheGamesDbApiKey", string.Empty); }
            set { SetValue("TheGamesDbApiKey", value); }
        }

        public bool MetadataBoxArt2d
        {
            get { return GetValueBoolean("MetadataBoxArt2d", true); }
            set { SetValue("MetadataBoxArt2d", value); }
        }

        public bool MetadataBoxArt3d
        {
            get { return GetValueBoolean("MetadataBoxArt3d", true); }
            set { SetValue("MetadataBoxArt3d", value); }
        }

        public bool MetadataTitleScreens
        {
            get { return GetValueBoolean("MetadataTitleScreens", true); }
            set { SetValue("MetadataTitleScreens", value); }
        }

        public bool MetadataScreenshots
        {
            get { return GetValueBoolean("MetadataScreenshots", true); }
            set { SetValue("MetadataScreenshots", value); }
        }

        public bool MetadataClearLogos
        {
            get { return GetValueBoolean("MetadataClearLogos", true); }
            set { SetValue("MetadataClearLogos", value); }
        }

        public bool MetadataMediaScans
        {
            get { return GetValueBoolean("MetadataMediaScans", false); }
            set { SetValue("MetadataMediaScans", value); }
        }

        public bool MetadataVideoPreviews
        {
            get { return GetValueBoolean("MetadataVideoPreviews", false); }
            set { SetValue("MetadataVideoPreviews", value); }
        }

        public bool MetadataManualsPdf
        {
            get { return GetValueBoolean("MetadataManualsPdf", true); }
            set { SetValue("MetadataManualsPdf", value); }
        }

        public bool MetadataPublishingMetadata
        {
            get { return GetValueBoolean("MetadataPublishingMetadata", true); }
            set { SetValue("MetadataPublishingMetadata", value); }
        }

        public bool MetadataGenerateGamelistXml
        {
            get { return GetValueBoolean("MetadataGenerateGamelistXml", true); }
            set { SetValue("MetadataGenerateGamelistXml", value); }
        }

        public string ProwlarrUrl
        {
            get { return GetValue("ProwlarrUrl", string.Empty); }
            set { SetValue("ProwlarrUrl", value); }
        }

        public string ProwlarrApiKey
        {
            get { return GetValue("ProwlarrApiKey", string.Empty); }
            set { SetValue("ProwlarrApiKey", value); }
        }

        public string GitHubToken
        {
            get { return GetValue("GitHubToken", string.Empty); }
            set { SetValue("GitHubToken", value); }
        }

        public bool ProwlarrSyncUsenet
        {
            get { return GetValueBoolean("ProwlarrSyncUsenet", true); }
            set { SetValue("ProwlarrSyncUsenet", value); }
        }

        public bool ProwlarrSyncTorrent
        {
            get { return GetValueBoolean("ProwlarrSyncTorrent", true); }
            set { SetValue("ProwlarrSyncTorrent", value); }
        }

        public bool ProwlarrOnlyGameCategories
        {
            get { return GetValueBoolean("ProwlarrOnlyGameCategories", false); }
            set { SetValue("ProwlarrOnlyGameCategories", value); }
        }

        public bool ProwlarrRemoveStaleIndexers
        {
            get { return GetValueBoolean("ProwlarrRemoveStaleIndexers", false); }
            set { SetValue("ProwlarrRemoveStaleIndexers", value); }
        }

        public CertificateValidationType CertificateValidation =>
            GetValueEnum("CertificateValidation", CertificateValidationType.Enabled);

        public string ApplicationUrl => GetValue("ApplicationUrl", string.Empty);

        public bool TrustCgnatIpAddresses
        {
            get { return GetValueBoolean("TrustCgnatIpAddresses", false); }
            set { SetValue("TrustCgnatIpAddresses", value); }
        }

        private string GetValue(string key)
        {
            return GetValue(key, string.Empty);
        }

        private bool GetValueBoolean(string key, bool defaultValue = false)
        {
            return Convert.ToBoolean(GetValue(key, defaultValue));
        }

        private int GetValueInt(string key, int defaultValue = 0)
        {
            return Convert.ToInt32(GetValue(key, defaultValue));
        }

        private double GetValueDouble(string key, double defaultValue = 0)
        {
            return Convert.ToDouble(GetValue(key, defaultValue), CultureInfo.InvariantCulture);
        }

        private T GetValueEnum<T>(string key, T defaultValue)
        {
            return (T)Enum.Parse(typeof(T), GetValue(key, defaultValue), true);
        }

        public string GetValue(string key, object defaultValue, bool persist = false)
        {
            key = key.ToLowerInvariant();
            Ensure.That(key, () => key).IsNotNullOrWhiteSpace();

            EnsureCache();

            if (_cache.TryGetValue(key, out var dbValue) && dbValue != null && !string.IsNullOrEmpty(dbValue))
            {
                return dbValue;
            }

            _logger.Trace("Using default config value for '{0}' defaultValue:'{1}'", key, defaultValue);

            if (persist)
            {
                SetValue(key, defaultValue.ToString());
            }

            return defaultValue.ToString();
        }

        private void SetValue(string key, bool value)
        {
            SetValue(key, value.ToString());
        }

        private void SetValue(string key, int value)
        {
            SetValue(key, value.ToString());
        }

        private void SetValue(string key, double value)
        {
            SetValue(key, value.ToString(CultureInfo.InvariantCulture));
        }

        private void SetValue(string key, Enum value)
        {
            SetValue(key, value.ToString().ToLower());
        }

        private void SetValue(string key, string value)
        {
            key = key.ToLowerInvariant();

            _logger.Trace("Writing Setting to database. Key:'{0}' Value:'{1}'", key, value);
            _repository.Upsert(key, value);

            ClearCache();
        }

        private void EnsureCache()
        {
            lock (_cache)
            {
                if (!_cache.Any())
                {
                    var all = _repository.All();
                    _cache = all.ToDictionary(c => c.Key.ToLower(), c => c.Value);
                }
            }
        }

        private static void ClearCache()
        {
            lock (_cache)
            {
                _cache = new Dictionary<string, string>();
            }
        }
    }
}
