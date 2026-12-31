using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Http.Proxy;
using Controllarr.Core.Configuration.Events;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Security;
using NLog;

namespace Controllarr.Core.Configuration
{
    public class ConfigService : IConfigService
    {
        private static readonly object CacheLock = new object();
        private static Dictionary<string, string> _cache;

        private readonly IConfigRepository _repository;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public ConfigService(IConfigRepository repository, IEventAggregator eventAggregator, Logger logger)
        {
            _repository = repository;
            _eventAggregator = eventAggregator;
            _logger = logger;
            lock (CacheLock)
            {
                _cache = new Dictionary<string, string>();
            }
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

                var rawNewValue = configValue.Value.ToString();
                if (string.Equals(configValue.Key, nameof(HiddenRegions), StringComparison.OrdinalIgnoreCase))
                {
                    rawNewValue = HiddenRegionsHelper.NormalizeHiddenRegionsString(rawNewValue);
                }

                var equal = rawNewValue.Equals(currentValue.ToString());

                if (!equal)
                {
                    hasUpdated = true;
                    SetValue(configValue.Key, rawNewValue);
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

        public int MinimumAge
        {
            get { return GetValueInt("MinimumAge", 0); }

            set { SetValue("MinimumAge", value); }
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
            get { return GetValueBoolean("CreateEmptyPlatformFolders", false); }

            set { SetValue("CreateEmptyPlatformFolders", value); }
        }

        public bool DeleteEmptyFolders
        {
            get { return GetValueBoolean("DeleteEmptyFolders", false); }

            set { SetValue("DeleteEmptyFolders", value); }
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

        public string CartridgeArchiveFormat
        {
            get { return GetValue("CartridgeArchiveFormat", "zip"); }
            set { SetValue("CartridgeArchiveFormat", value); }
        }

        public string DiscArchiveFormat
        {
            get { return GetValue("DiscArchiveFormat", "chd"); }
            set { SetValue("DiscArchiveFormat", value); }
        }

        public string ChdmanPath
        {
            get { return GetValue("ChdmanPath", string.Empty); }
            set { SetValue("ChdmanPath", value); }
        }

        public string DolphinToolPath
        {
            get { return GetValue("DolphinToolPath", string.Empty); }
            set { SetValue("DolphinToolPath", value); }
        }

        public string UnverifiedRomPolicy
        {
            get { return GetValue("UnverifiedRomPolicy", "reject"); }
            set { SetValue("UnverifiedRomPolicy", value); }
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

        public int FirstDayOfWeek
        {
            get { return GetValueInt("FirstDayOfWeek", (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek); }

            set { SetValue("FirstDayOfWeek", value); }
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
            get { return GetValueBoolean("EnableColorImpreleasedMode", false); }

            set { SetValue("EnableColorImpreleasedMode", value); }
        }

        public string ConsoleRegion
        {
            get { return GetValue("ConsoleRegion", "US"); }

            set { SetValue("ConsoleRegion", value); }
        }

        public bool MatchConsoleTheme
        {
            get { return GetValueBoolean("MatchConsoleTheme", true); }

            set { SetValue("MatchConsoleTheme", value); }
        }

        public bool AutoDownloadRequiredBios
        {
            get { return GetValueBoolean("AutoDownloadRequiredBios", false); }

            set { SetValue("AutoDownloadRequiredBios", value); }
        }

        public string HiddenRegions
        {
            get { return GetValue("HiddenRegions", string.Empty); }

            set { SetValue("HiddenRegions", HiddenRegionsHelper.NormalizeHiddenRegionsString(value)); }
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

        public bool EnableMisterMedia
        {
            get { return GetValueBoolean("EnableMisterMedia", true); }
            set { SetValue("EnableMisterMedia", value); }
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

        public string ScreenScraperDevId
        {
            get { return GetValue("ScreenScraperDevId", string.Empty); }
            set { SetValue("ScreenScraperDevId", value); }
        }

        public string ScreenScraperDevPassword
        {
            get { return GetValue("ScreenScraperDevPassword", string.Empty); }
            set { SetValue("ScreenScraperDevPassword", value); }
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

        public string CollectionPreferencesJson
        {
            get { return GetValue("CollectionPreferencesJson", string.Empty); }
            set { SetValue("CollectionPreferencesJson", value); }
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

            string dbValue;
            lock (CacheLock)
            {
                EnsureCache();
                _cache.TryGetValue(key, out dbValue);
            }

            if (dbValue != null && !string.IsNullOrEmpty(dbValue))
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
            lock (CacheLock)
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
            lock (CacheLock)
            {
                _cache = new Dictionary<string, string>();
            }
        }
    }
}
