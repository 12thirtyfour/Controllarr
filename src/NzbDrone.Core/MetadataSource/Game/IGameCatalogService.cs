using System;
using System.Collections.Generic;

namespace NzbDrone.Core.MetadataSource.Game
{
    public class PlatformHardwareDescriptor
    {
        public string MisterCore { get; set; }
        public string MisterRelativePath { get; set; }
        public string AnaloguePocketCore { get; set; }
        public string AnaloguePocketRelativePath { get; set; }
        public string OnionOsCode { get; set; }
        public string EmulationStationSlug { get; set; }
        public string BatoceraSlug { get; set; }
        public string EverdriveFolder { get; set; }
        public string RetroArchSystem { get; set; }
        public List<string> SupportedDevices { get; set; } = new List<string>();
    }

    public class PlatformMediaCapabilities
    {
        public bool IsOpticalRedump { get; set; }
        public bool SupportsChd { get; set; }
        public bool SupportsRvz { get; set; }
    }

    public class PlatformCatalogEntry
    {
        public int CatalogId { get; set; }
        public string Name { get; set; }
        public string ShortName { get; set; }
        public string Slug { get; set; }
        public string Manufacturer { get; set; }
        public int ReleaseYear { get; set; }
        public string LibretroSystemName { get; set; }
        public string RepresentativeBoxartName { get; set; }
        public string Overview { get; set; }
        public List<string> Aliases { get; set; } = new List<string>();
        public List<string> Extensions { get; set; } = new List<string>();
        public PlatformHardwareDescriptor Hardware { get; set; } = new PlatformHardwareDescriptor();
        public PlatformMediaCapabilities Media { get; set; } = new PlatformMediaCapabilities();
    }

    public class PlatformVerificationInfo
    {
        public List<string> Databases { get; set; } = new List<string>();
        public List<string> Methods { get; set; } = new List<string>();
    }

    public class GameCatalogEntry
    {
        public int CatalogId { get; set; }
        public string Title { get; set; }
        public string BaseTitle { get; set; }
        public string RevisionTag { get; set; }
        public bool IsLatestRevision { get; set; }
        public bool IsInitialRelease { get; set; }
        public string NoIntroName { get; set; }
        public int PlatformCatalogId { get; set; }
        public string PlatformSlug { get; set; }
        public string PlatformName { get; set; }
        public string PlatformShortName { get; set; }
        public string Manufacturer { get; set; }
        public int RegionNumber { get; set; }
        public int RegionId => RegionNumber;
        public string RegionName { get; set; }
        public bool HasExplicitRegion { get; set; }
        public int GameNumber { get; set; }
        public int AbsoluteGameNumber { get; set; }
        public int ReleaseYear { get; set; }
        public string ReleaseDateString { get; set; }
        public DateTime ReleaseDate { get; set; }
        public DateTime FirstAired { get => ReleaseDate; set => ReleaseDate = value; }
        public string Overview { get; set; }
        public string PosterUrl { get; set; }
        public string VerificationSource { get; set; }
        public string TitleId { get; set; }
        public string ExpectedCrc32 { get; set; }
        public string ExpectedMd5 { get; set; }
        public string ExpectedSha1 { get; set; }
        public string ExpectedSha256 { get; set; }
    }

    public interface IGameCatalogService
    {
        bool IsGameTvdbId(int tvdbId);
        bool TryGetGameEntry(int tvdbId, out GameCatalogEntry entry);
        bool TryFindGameByHash(int platformTvdbId, string sha256, string sha1, string md5, string crc32, out GameCatalogEntry entry);
        bool TryGetPlatformEntry(int tvdbId, out PlatformCatalogEntry entry);
        bool TryGetPlatformEntryBySlug(string slug, out PlatformCatalogEntry entry);
        void RegisterGameSelection(int gameTvdbId);
        bool HasPendingGameSelections(int platformTvdbId);
        HashSet<int> GetSelectedGameIdsForPlatform(int platformTvdbId);
        void ClearPendingPlatformSelections(int platformTvdbId);
        void InvalidatePlatformCache(int? platformTvdbId = null);
        int SyncPlatformDatCatalogs(int platformTvdbId, bool forceRefresh = false, string seasonType = null);
        PlatformCatalogEntry InferPlatformForText(string text);
        Platforms.Game CreateEpisodeForGame(GameCatalogEntry game, int seriesId, bool monitored);
    }
}
