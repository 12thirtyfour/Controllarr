using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MetadataSource.Game
{
    public class DatImportRequestModel
    {
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string Format { get; set; } = string.Empty;
    }

    public class DatImportResultModel
    {
        public DatFile DatFile { get; set; }
        public int EntryCount { get; set; }
    }

    public class MetadataScraperConfigModel
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool RequiresCredentials { get; set; }
        public bool Enabled { get; set; }
        public int Priority { get; set; } = 1;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string DevId { get; set; } = string.Empty;
        public string DevPassword { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public bool PublishingMetadata { get; set; } = true;
        public bool BoxArt2d { get; set; } = true;
        public bool BoxArt3d { get; set; } = true;
        public bool Screenshots { get; set; } = true;
        public bool TitleScreens { get; set; } = true;
        public bool ClearLogos { get; set; } = true;
        public bool VideoPreviews { get; set; }
        public bool ManualsPdf { get; set; } = true;
        public int CooldownRemainingSeconds { get; set; }
        public string CooldownReason { get; set; } = string.Empty;
        public string QuotaSummary { get; set; } = string.Empty;
    }

    public class MetadataScraperTestResultModel
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string QuotaSummary { get; set; } = string.Empty;
    }

    public class UnifiedMetadataSettingsModel
    {
        public bool GenerateGamelistXml { get; set; } = true;
        public List<MetadataScraperConfigModel> Scrapers { get; set; } = new List<MetadataScraperConfigModel>();
    }

    public class MetadataSourceConfigModel
    {
        public bool EnableNoIntroLibretro { get; set; } = true;
        public bool EnableHtgdbSmdb { get; set; } = true;
        public bool EnableIgdb { get; set; }
        public string IgdbClientId { get; set; } = string.Empty;
        public string IgdbClientSecret { get; set; } = string.Empty;
        public bool EnableScreenScraper { get; set; }
        public string ScreenScraperUsername { get; set; } = string.Empty;
        public string ScreenScraperPassword { get; set; } = string.Empty;
        public string ScreenScraperDevId { get; set; } = string.Empty;
        public string ScreenScraperDevPassword { get; set; } = string.Empty;
        public bool EnableTheGamesDb { get; set; }
        public string TheGamesDbApiKey { get; set; } = string.Empty;
        public bool EnableLaunchBox { get; set; } = true;
    }

    public class GameMediaAssetSettingsModel
    {
        public bool BoxArt2d { get; set; } = true;
        public bool BoxArt3d { get; set; } = true;
        public bool TitleScreens { get; set; } = true;
        public bool Screenshots { get; set; } = true;
        public bool ClearLogos { get; set; } = true;
        public bool MediaScans { get; set; }
        public bool VideoPreviews { get; set; }
        public bool ManualsPdf { get; set; } = true;
        public bool PublishingMetadata { get; set; } = true;
        public bool GenerateGamelistXml { get; set; } = true;
    }

    public class GameMediaMetadataModel
    {
        public int GameId { get; set; }
        public int PlatformId { get; set; }
        public string Description { get; set; }
        public string ReleaseDate { get; set; }
        public string Developer { get; set; }
        public string Publisher { get; set; }
        public string Genre { get; set; }
        public string Players { get; set; }
        public string Rating { get; set; }
        public string Box2dUrl { get; set; }
        public string Box3dUrl { get; set; }
        public string MarqueeUrl { get; set; }
        public string ScreenshotUrl { get; set; }
        public string TitleScreenUrl { get; set; }
        public string VideoUrl { get; set; }
        public string ManualUrl { get; set; }
        public bool HasAnyAssets { get; set; }
    }

    public class DatDatabaseSummaryModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public int EntryCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class DatVerificationMatrixRowModel
    {
        public string PlatformKey { get; set; } = string.Empty;
        public string PlatformSlug { get; set; } = string.Empty;
        public string PlatformName { get; set; } = string.Empty;
        public bool InLibrary { get; set; }
        public bool HasNoIntro { get; set; }
        public bool HasRedump { get; set; }
        public bool HasSmdb { get; set; }
        public bool HasTosec { get; set; }
        public List<string> SupplementalSources { get; set; } = new List<string>();
        public List<DatDatabaseSummaryModel> Databases { get; set; } = new List<DatDatabaseSummaryModel>();
        public int TotalEntries { get; set; }
        public int Crc32Count { get; set; }
        public int Md5Count { get; set; }
        public int Sha1Count { get; set; }
        public int Sha256Count { get; set; }
        public int ChdSha1Count { get; set; }
        public DateTime? LastUpdatedUtc { get; set; }
    }

    public class DatVerificationMatrixModel
    {
        public int CachedPlatformCount { get; set; }
        public int TotalDatabases { get; set; }
        public int TotalVerifiedEntries { get; set; }
        public int TotalCrc32 { get; set; }
        public int TotalMd5 { get; set; }
        public int TotalSha1 { get; set; }
        public int TotalSha256 { get; set; }
        public int TotalChdSha1 { get; set; }
        public List<DatVerificationMatrixRowModel> Rows { get; set; } = new List<DatVerificationMatrixRowModel>();
    }

    public class DatVerificationEntrySampleModel
    {
        public int Id { get; set; }
        public string GameName { get; set; } = string.Empty;
        public string RomName { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;
        public long Size { get; set; }
        public string SourceDatabase { get; set; } = string.Empty;
        public string Crc32 { get; set; } = string.Empty;
        public string Md5 { get; set; } = string.Empty;
        public string Sha1 { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public string ChdSha1 { get; set; } = string.Empty;
    }

    public interface IGameMediaAssetService
    {
        UnifiedMetadataSettingsModel GetUnifiedSettings();
        UnifiedMetadataSettingsModel SaveUnifiedSettings(UnifiedMetadataSettingsModel model);
        MetadataScraperTestResultModel TestScraperConnection(MetadataScraperConfigModel scraper);
        MetadataSourceConfigModel GetMetadataSources();
        MetadataSourceConfigModel SaveMetadataSources(MetadataSourceConfigModel config);
        GameMediaAssetSettingsModel GetMediaAssetSettings();
        GameMediaAssetSettingsModel SaveMediaAssetSettings(GameMediaAssetSettingsModel settings);
        string GeneratePlatformGamelistXml(Platform platform);
        void ScrapeMediaAssetsForImportedRom(Platform platform, RomFile romFile, Platforms.Game game);
        void SyncMissingMediaAssets(int? platformId = null, CancellationToken cancellationToken = default);
        void SyncAllPlatforms();
        List<DatFile> GetDatFiles();
        DatVerificationMatrixModel GetDatVerificationMatrix();
        List<DatVerificationEntrySampleModel> GetDatVerificationEntries(string platformKey, string query = null, int limit = 50);
        DatImportResultModel ImportDatOrSmdb(DatImportRequestModel request);
        GameMediaMetadataModel GetGameMediaMetadata(int gameId);
        string ResolveGameMediaAssetPath(int gameId, string assetType);
        Stream OpenGameMediaAssetStream(int gameId, string assetType, out string contentType);
    }
}
