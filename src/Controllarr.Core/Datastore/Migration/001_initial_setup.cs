using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(1)]
    public class initial_setup : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("AutoTagging")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Specifications").AsString().NotNullable().WithDefaultValue("[]")
                  .WithColumn("RemoveTagsAutomatically").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("Tags").AsString().NotNullable().WithDefaultValue("[]");
            Create.Index("IX_AutoTagging_Name").OnTable("AutoTagging").OnColumn("Name").Ascending().WithOptions().Unique();

            Create.TableForModel("Blocklist")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("GameIds").AsString().NotNullable()
                  .WithColumn("SourceTitle").AsString().NotNullable()
                  .WithColumn("Quality").AsString().NotNullable()
                  .WithColumn("Date").AsDateTimeOffset().NotNullable()
                  .WithColumn("PublishedDate").AsDateTimeOffset().Nullable()
                  .WithColumn("Size").AsInt64().Nullable()
                  .WithColumn("Protocol").AsInt32().Nullable()
                  .WithColumn("Indexer").AsString().Nullable()
                  .WithColumn("Message").AsString().Nullable()
                  .WithColumn("TorrentInfoHash").AsString().Nullable()
                  .WithColumn("Languages").AsString().NotNullable()
                  .WithColumn("IndexerFlags").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("ReleaseType").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("Source").AsString().Nullable();
            Create.Index("IX_Blacklist_SeriesId").OnTable("Blocklist").OnColumn("PlatformId").Ascending();

            Create.TableForModel("Commands")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Body").AsString().NotNullable()
                  .WithColumn("Priority").AsInt32().NotNullable()
                  .WithColumn("Status").AsInt32().NotNullable()
                  .WithColumn("QueuedAt").AsDateTimeOffset().NotNullable()
                  .WithColumn("StartedAt").AsDateTimeOffset().Nullable()
                  .WithColumn("EndedAt").AsDateTimeOffset().Nullable()
                  .WithColumn("Duration").AsString().Nullable()
                  .WithColumn("Exception").AsString().Nullable()
                  .WithColumn("Trigger").AsInt32().NotNullable()
                  .WithColumn("Result").AsInt32().NotNullable();

            Create.TableForModel("Config")
                  .WithColumn("Key").AsString().NotNullable()
                  .WithColumn("Value").AsString().NotNullable();
            Create.Index("IX_Config_Key").OnTable("Config").OnColumn("Key").Ascending().WithOptions().Unique();

            Create.TableForModel("CustomFilters")
                  .WithColumn("Type").AsString().NotNullable()
                  .WithColumn("Label").AsString().NotNullable()
                  .WithColumn("Filters").AsString().NotNullable();

            Create.TableForModel("CustomFormats")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Specifications").AsString().NotNullable().WithDefaultValue("[]")
                  .WithColumn("IncludeCustomFormatWhenRenaming").AsBoolean().NotNullable().WithDefaultValue(false);
            Create.Index("IX_CustomFormats_Name").OnTable("CustomFormats").OnColumn("Name").Ascending().WithOptions().Unique();

            Create.TableForModel("DatEntries")
                  .WithColumn("DatFileId").AsInt32().NotNullable()
                  .WithColumn("GameName").AsString().Nullable()
                  .WithColumn("RomName").AsString().Nullable()
                  .WithColumn("Size").AsInt64().NotNullable()
                  .WithColumn("Crc32").AsString().Nullable()
                  .WithColumn("Md5").AsString().Nullable()
                  .WithColumn("Sha1").AsString().Nullable()
                  .WithColumn("Region").AsString().Nullable()
                  .WithColumn("Status").AsString().Nullable()
                  .WithColumn("Sha256").AsString().Nullable()
                  .WithColumn("SmdbPath").AsString().Nullable()
                  .WithColumn("ChdSha1").AsString().Nullable();
            Create.Index("IX_DatEntries_ChdSha1").OnTable("DatEntries").OnColumn("ChdSha1").Ascending();
            Create.Index("IX_DatEntries_Sha256").OnTable("DatEntries").OnColumn("Sha256").Ascending();
            Create.Index("IX_DatEntries_DatFileId").OnTable("DatEntries").OnColumn("DatFileId").Ascending();
            Create.Index("IX_DatEntries_Sha1").OnTable("DatEntries").OnColumn("Sha1").Ascending();
            Create.Index("IX_DatEntries_Md5").OnTable("DatEntries").OnColumn("Md5").Ascending();
            Create.Index("IX_DatEntries_Crc32").OnTable("DatEntries").OnColumn("Crc32").Ascending();

            Create.TableForModel("DatFiles")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Description").AsString().Nullable()
                  .WithColumn("Version").AsString().Nullable()
                  .WithColumn("Author").AsString().Nullable()
                  .WithColumn("Category").AsString().Nullable()
                  .WithColumn("CreatedAt").AsDateTimeOffset().NotNullable()
                  .WithColumn("ContentHash").AsString().Nullable();

            Create.TableForModel("DelayProfiles")
                  .WithColumn("EnableUsenet").AsBoolean().NotNullable()
                  .WithColumn("EnableTorrent").AsBoolean().NotNullable()
                  .WithColumn("PreferredProtocol").AsInt32().NotNullable()
                  .WithColumn("UsenetDelay").AsInt32().NotNullable()
                  .WithColumn("TorrentDelay").AsInt32().NotNullable()
                  .WithColumn("Order").AsInt32().NotNullable()
                  .WithColumn("Tags").AsString().NotNullable()
                  .WithColumn("BypassIfHighestQuality").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("BypassIfAboveCustomFormatScore").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("MinimumCustomFormatScore").AsInt32().Nullable()
                  .WithColumn("EnableHttp").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("HttpDelay").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("ProtocolPriority").AsString().Nullable();

            Create.TableForModel("DownloadClientStatus")
                  .WithColumn("ProviderId").AsInt32().NotNullable()
                  .WithColumn("InitialFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("MostRecentFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("EscalationLevel").AsInt32().NotNullable()
                  .WithColumn("DisabledTill").AsDateTimeOffset().Nullable();
            Create.Index("IX_DownloadClientStatus_ProviderId").OnTable("DownloadClientStatus").OnColumn("ProviderId").Ascending().WithOptions().Unique();

            Create.TableForModel("DownloadClients")
                  .WithColumn("Enable").AsBoolean().NotNullable()
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Implementation").AsString().NotNullable()
                  .WithColumn("Settings").AsString().NotNullable()
                  .WithColumn("ConfigContract").AsString().NotNullable()
                  .WithColumn("Priority").AsInt32().NotNullable().WithDefaultValue(1)
                  .WithColumn("RemoveCompletedDownloads").AsBoolean().NotNullable().WithDefaultValue(true)
                  .WithColumn("RemoveFailedDownloads").AsBoolean().NotNullable().WithDefaultValue(true)
                  .WithColumn("Tags").AsString().Nullable();

            Create.TableForModel("DownloadHistory")
                  .WithColumn("EventType").AsInt32().NotNullable()
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("DownloadId").AsString().NotNullable()
                  .WithColumn("SourceTitle").AsString().NotNullable()
                  .WithColumn("Date").AsDateTimeOffset().NotNullable()
                  .WithColumn("Protocol").AsInt32().Nullable()
                  .WithColumn("IndexerId").AsInt32().Nullable()
                  .WithColumn("DownloadClientId").AsInt32().Nullable()
                  .WithColumn("Release").AsString().Nullable()
                  .WithColumn("Data").AsString().Nullable();
            Create.Index("IX_DownloadHistory_DownloadId").OnTable("DownloadHistory").OnColumn("DownloadId").Ascending();
            Create.Index("IX_DownloadHistory_SeriesId").OnTable("DownloadHistory").OnColumn("PlatformId").Ascending();
            Create.Index("IX_DownloadHistory_EventType").OnTable("DownloadHistory").OnColumn("EventType").Ascending();

            Create.TableForModel("ExtraFiles")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("RegionNumber").AsInt32().NotNullable()
                  .WithColumn("RomFileId").AsInt32().NotNullable()
                  .WithColumn("RelativePath").AsString().NotNullable()
                  .WithColumn("Extension").AsString().NotNullable()
                  .WithColumn("Added").AsDateTimeOffset().NotNullable()
                  .WithColumn("LastUpdated").AsDateTimeOffset().NotNullable();

            Create.TableForModel("FileHashCache")
                  .WithColumn("FilePath").AsString().NotNullable()
                  .WithColumn("FileLength").AsInt32().NotNullable()
                  .WithColumn("LastWriteTicks").AsInt32().NotNullable()
                  .WithColumn("IncludedSha256").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("HashesJson").AsString().NotNullable()
                  .WithColumn("UpdatedAt").AsDateTimeOffset().NotNullable();
            Create.Index("IX_FileHashCache_FilePath").OnTable("FileHashCache").OnColumn("FilePath").Ascending().WithOptions().Unique();

            Create.TableForModel("GamePlatforms")
                  .WithColumn("Name").AsString().Nullable()
                  .WithColumn("Slug").AsString().Nullable()
                  .WithColumn("IgdbId").AsInt32().Nullable()
                  .WithColumn("Overview").AsString().Nullable()
                  .WithColumn("Path").AsString().Nullable()
                  .WithColumn("Monitored").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("RootFolderPath").AsString().Nullable()
                  .WithColumn("CollectionStrategy").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("RevisionPreference").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("Code").AsString().Nullable()
                  .WithColumn("ReleaseYear").AsInt32().Nullable();
            Create.Index("IX_GamePlatforms_Slug").OnTable("GamePlatforms").OnColumn("Slug").Ascending().WithOptions().Unique();

            Create.TableForModel("GameReleases")
                  .WithColumn("GameTitleId").AsInt32().NotNullable()
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().Nullable()
                  .WithColumn("ReleaseName").AsString().Nullable()
                  .WithColumn("VersionTag").AsString().Nullable()
                  .WithColumn("Revision").AsString().Nullable()
                  .WithColumn("Region").AsString().Nullable()
                  .WithColumn("Monitored").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("FileId").AsInt32().Nullable();
            Create.Index("IX_GameReleases_PlatformId").OnTable("GameReleases").OnColumn("PlatformId").Ascending();
            Create.Index("IX_GameReleases_GameTitleId").OnTable("GameReleases").OnColumn("GameTitleId").Ascending();

            Create.TableForModel("GameTitles")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().Nullable()
                  .WithColumn("CleanTitle").AsString().Nullable()
                  .WithColumn("IgdbId").AsInt32().Nullable()
                  .WithColumn("Monitored").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("ProviderId").AsString().Nullable()
                  .WithColumn("PinnedVersion").AsString().Nullable();
            Create.Index("IX_GameTitles_PlatformId").OnTable("GameTitles").OnColumn("PlatformId").Ascending();

            Create.TableForModel("Games")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("RegionNumber").AsInt32().NotNullable()
                  .WithColumn("GameNumber").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().Nullable()
                  .WithColumn("Overview").AsString().Nullable()
                  .WithColumn("RomFileId").AsInt32().Nullable()
                  .WithColumn("AbsoluteGameNumber").AsInt32().Nullable()
                  .WithColumn("Monitored").AsBoolean().Nullable()
                  .WithColumn("ReleaseDateUtc").AsDateTimeOffset().Nullable()
                  .WithColumn("ReleaseDate").AsString().Nullable()
                  .WithColumn("Ratings").AsString().Nullable()
                  .WithColumn("Images").AsString().Nullable()
                  .WithColumn("LastSearchTime").AsDateTimeOffset().Nullable()
                  .WithColumn("AiredAfterSeasonNumber").AsInt32().Nullable()
                  .WithColumn("AiredBeforeSeasonNumber").AsInt32().Nullable()
                  .WithColumn("AiredBeforeEpisodeNumber").AsInt32().Nullable()
                  .WithColumn("CatalogId").AsInt32().Nullable()
                  .WithColumn("FinaleType").AsString().Nullable();
            Create.Index("IX_Episodes_SeriesId_AirDate").OnTable("Games").OnColumn("PlatformId").Ascending().OnColumn("ReleaseDate").Ascending();
            Create.Index("IX_Episodes_SeriesId_SeasonNumber_EpisodeNumber").OnTable("Games").OnColumn("PlatformId").Ascending().OnColumn("RegionNumber").Ascending().OnColumn("GameNumber").Ascending();
            Create.Index("IX_Episodes_SeriesId").OnTable("Games").OnColumn("PlatformId").Ascending();
            Create.Index("IX_Episodes_EpisodeFileId").OnTable("Games").OnColumn("RomFileId").Ascending();

            Create.TableForModel("History")
                  .WithColumn("GameId").AsInt32().NotNullable()
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("SourceTitle").AsString().NotNullable()
                  .WithColumn("Date").AsDateTimeOffset().NotNullable()
                  .WithColumn("Quality").AsString().NotNullable()
                  .WithColumn("Data").AsString().NotNullable()
                  .WithColumn("EventType").AsInt32().Nullable()
                  .WithColumn("DownloadId").AsString().Nullable()
                  .WithColumn("Languages").AsString().NotNullable();
            Create.Index("IX_History_SeriesId").OnTable("History").OnColumn("PlatformId").Ascending();
            Create.Index("IX_History_DownloadId_Date").OnTable("History").OnColumn("DownloadId").Ascending().OnColumn("Date").Ascending();
            Create.Index("IX_History_EpisodeId_Date").OnTable("History").OnColumn("GameId").Ascending().OnColumn("Date").Ascending();
            Create.Index("IX_History_EventType").OnTable("History").OnColumn("EventType").Ascending();
            Create.Index("IX_History_Date").OnTable("History").OnColumn("Date").Ascending();

            Create.TableForModel("ImportFolders")
                  .WithColumn("Path").AsString().NotNullable();
            Create.Index("IX_ImportFolders_Path").OnTable("ImportFolders").OnColumn("Path").Ascending().WithOptions().Unique();

            Create.TableForModel("ImportListExclusions")
                  .WithColumn("CatalogId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().NotNullable();
            Create.Index("IX_ImportListExclusions_TvdbId").OnTable("ImportListExclusions").OnColumn("CatalogId").Ascending().WithOptions().Unique();

            Create.TableForModel("ImportListItems")
                  .WithColumn("ImportListId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().NotNullable()
                  .WithColumn("TvdbId").AsInt32().NotNullable()
                  .WithColumn("Year").AsInt32().Nullable()
                  .WithColumn("TmdbId").AsInt32().Nullable()
                  .WithColumn("ImdbId").AsString().Nullable()
                  .WithColumn("MalId").AsInt32().Nullable()
                  .WithColumn("AniListId").AsInt32().Nullable()
                  .WithColumn("ReleaseDate").AsDateTimeOffset().Nullable();

            Create.TableForModel("ImportListStatus")
                  .WithColumn("ProviderId").AsInt32().NotNullable()
                  .WithColumn("InitialFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("MostRecentFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("EscalationLevel").AsInt32().NotNullable()
                  .WithColumn("DisabledTill").AsDateTimeOffset().Nullable()
                  .WithColumn("LastInfoSync").AsDateTimeOffset().Nullable()
                  .WithColumn("HasRemovedItemSinceLastClean").AsBoolean().NotNullable().WithDefaultValue(false);
            Create.Index("IX_ImportListStatus_ProviderId").OnTable("ImportListStatus").OnColumn("ProviderId").Ascending().WithOptions().Unique();

            Create.TableForModel("ImportLists")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Implementation").AsString().NotNullable()
                  .WithColumn("Settings").AsString().Nullable()
                  .WithColumn("ConfigContract").AsString().Nullable()
                  .WithColumn("EnableAutomaticAdd").AsBoolean().Nullable()
                  .WithColumn("RootFolderPath").AsString().NotNullable()
                  .WithColumn("ShouldMonitor").AsInt32().NotNullable()
                  .WithColumn("QualityProfileId").AsInt32().NotNullable()
                  .WithColumn("Tags").AsString().Nullable()
                  .WithColumn("SeriesType").AsInt32().NotNullable()
                  .WithColumn("RegionFolder").AsInt32().NotNullable()
                  .WithColumn("SearchForMissingEpisodes").AsBoolean().NotNullable()
                  .WithColumn("MonitorNewItems").AsInt32().NotNullable()
                  .WithColumn("Language").AsInt32().Nullable()
                  .WithColumn("TagExisting").AsBoolean().NotNullable().WithDefaultValue(false);
            Create.Index("IX_ImportLists_Name").OnTable("ImportLists").OnColumn("Name").Ascending().WithOptions().Unique();

            Create.TableForModel("IndexerStatus")
                  .WithColumn("ProviderId").AsInt32().NotNullable()
                  .WithColumn("InitialFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("MostRecentFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("EscalationLevel").AsInt32().NotNullable()
                  .WithColumn("DisabledTill").AsDateTimeOffset().Nullable()
                  .WithColumn("LastRssSyncReleaseInfo").AsString().Nullable();
            Create.Index("IX_IndexerStatus_ProviderId").OnTable("IndexerStatus").OnColumn("ProviderId").Ascending().WithOptions().Unique();

            Create.TableForModel("Indexers")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Implementation").AsString().NotNullable()
                  .WithColumn("Settings").AsString().Nullable()
                  .WithColumn("ConfigContract").AsString().Nullable()
                  .WithColumn("EnableRss").AsBoolean().Nullable()
                  .WithColumn("EnableAutomaticSearch").AsBoolean().Nullable()
                  .WithColumn("EnableInteractiveSearch").AsBoolean().NotNullable()
                  .WithColumn("Priority").AsInt32().NotNullable().WithDefaultValue(25)
                  .WithColumn("Tags").AsString().Nullable()
                  .WithColumn("DownloadClientId").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("SeasonSearchMaximumSingleEpisodeAge").AsInt32().NotNullable().WithDefaultValue(0);
            Create.Index("IX_Indexers_Name").OnTable("Indexers").OnColumn("Name").Ascending().WithOptions().Unique();

            Create.TableForModel("Metadata")
                  .WithColumn("Enable").AsBoolean().NotNullable()
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Implementation").AsString().NotNullable()
                  .WithColumn("Settings").AsString().NotNullable()
                  .WithColumn("ConfigContract").AsString().NotNullable();

            Create.TableForModel("MetadataFiles")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("Consumer").AsString().NotNullable()
                  .WithColumn("Type").AsInt32().NotNullable()
                  .WithColumn("RelativePath").AsString().NotNullable()
                  .WithColumn("LastUpdated").AsDateTimeOffset().NotNullable()
                  .WithColumn("RegionNumber").AsInt32().Nullable()
                  .WithColumn("RomFileId").AsInt32().Nullable()
                  .WithColumn("Hash").AsString().Nullable()
                  .WithColumn("Added").AsDateTimeOffset().Nullable()
                  .WithColumn("Extension").AsString().NotNullable();

            Create.TableForModel("NamingConfig")
                  .WithColumn("MultiEpisodeStyle").AsInt32().NotNullable()
                  .WithColumn("RenameEpisodes").AsBoolean().Nullable()
                  .WithColumn("StandardEpisodeFormat").AsString().Nullable()
                  .WithColumn("DailyEpisodeFormat").AsString().Nullable()
                  .WithColumn("RegionFolderFormat").AsString().Nullable()
                  .WithColumn("SeriesFolderFormat").AsString().Nullable()
                  .WithColumn("AnimeEpisodeFormat").AsString().Nullable()
                  .WithColumn("ReplaceIllegalCharacters").AsBoolean().NotNullable().WithDefaultValue(true)
                  .WithColumn("SpecialsFolderFormat").AsString().Nullable()
                  .WithColumn("ColonReplacementFormat").AsInt32().NotNullable().WithDefaultValue(4)
                  .WithColumn("CustomColonReplacementFormat").AsString().NotNullable().WithDefaultValue("");

            Create.TableForModel("NotificationStatus")
                  .WithColumn("ProviderId").AsInt32().NotNullable()
                  .WithColumn("InitialFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("MostRecentFailure").AsDateTimeOffset().Nullable()
                  .WithColumn("EscalationLevel").AsInt32().NotNullable()
                  .WithColumn("DisabledTill").AsDateTimeOffset().Nullable();
            Create.Index("IX_NotificationStatus_ProviderId").OnTable("NotificationStatus").OnColumn("ProviderId").Ascending().WithOptions().Unique();

            Create.TableForModel("Notifications")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("OnGrab").AsBoolean().NotNullable()
                  .WithColumn("OnDownload").AsBoolean().NotNullable()
                  .WithColumn("Settings").AsString().NotNullable()
                  .WithColumn("Implementation").AsString().NotNullable()
                  .WithColumn("ConfigContract").AsString().Nullable()
                  .WithColumn("OnUpgrade").AsBoolean().Nullable()
                  .WithColumn("Tags").AsString().Nullable()
                  .WithColumn("OnRename").AsBoolean().NotNullable()
                  .WithColumn("OnHealthIssue").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("IncludeHealthWarnings").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnSeriesDelete").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnEpisodeFileDelete").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnEpisodeFileDeleteForUpgrade").AsBoolean().NotNullable().WithDefaultValue(true)
                  .WithColumn("OnApplicationUpdate").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnManualInteractionRequired").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnSeriesAdd").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnHealthRestored").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnImportComplete").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnHashVerificationFailure").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnDatCatalogUpdate").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("OnDiscCompressionComplete").AsBoolean().NotNullable().WithDefaultValue(false);

            Create.TableForModel("PendingReleases")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().NotNullable()
                  .WithColumn("Added").AsDateTimeOffset().NotNullable()
                  .WithColumn("ParsedGameInfo").AsString().NotNullable()
                  .WithColumn("Release").AsString().NotNullable()
                  .WithColumn("Reason").AsInt32().NotNullable()
                  .WithColumn("AdditionalInfo").AsString().Nullable();

            Create.TableForModel("PlatformMappings")
                  .WithColumn("TvdbId").AsInt32().NotNullable()
                  .WithColumn("SeasonNumber").AsInt32().Nullable()
                  .WithColumn("SearchTerm").AsString().NotNullable()
                  .WithColumn("ParseTerm").AsString().NotNullable()
                  .WithColumn("Title").AsString().Nullable()
                  .WithColumn("Type").AsString().Nullable()
                  .WithColumn("SceneSeasonNumber").AsInt32().Nullable()
                  .WithColumn("FilterRegex").AsString().Nullable()
                  .WithColumn("SceneOrigin").AsString().Nullable()
                  .WithColumn("SearchMode").AsInt32().Nullable()
                  .WithColumn("Comment").AsString().Nullable()
                  .WithColumn("MappingId").AsString().Nullable();

            Create.TableForModel("PlatformTranslations")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().Nullable()
                  .WithColumn("CleanTitle").AsString().Nullable()
                  .WithColumn("Overview").AsString().Nullable()
                  .WithColumn("Language").AsInt32().NotNullable();
            Create.Index("IX_SeriesTranslations_SeriesId").OnTable("PlatformTranslations").OnColumn("PlatformId").Ascending();

            Create.TableForModel("Platforms")
                  .WithColumn("CatalogId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().NotNullable()
                  .WithColumn("TitleSlug").AsString().Nullable()
                  .WithColumn("CleanTitle").AsString().NotNullable()
                  .WithColumn("Status").AsInt32().NotNullable()
                  .WithColumn("Overview").AsString().Nullable()
                  .WithColumn("Images").AsString().NotNullable()
                  .WithColumn("Path").AsString().NotNullable()
                  .WithColumn("Monitored").AsBoolean().NotNullable()
                  .WithColumn("RegionFolder").AsInt32().NotNullable()
                  .WithColumn("LastInfoSync").AsDateTimeOffset().Nullable()
                  .WithColumn("LastDiskSync").AsDateTimeOffset().Nullable()
                  .WithColumn("SeriesType").AsInt32().NotNullable()
                  .WithColumn("UseSceneNumbering").AsBoolean().NotNullable()
                  .WithColumn("FirstReleased").AsDateTimeOffset().Nullable()
                  .WithColumn("NextAiring").AsDateTimeOffset().Nullable()
                  .WithColumn("Year").AsInt32().Nullable()
                  .WithColumn("Seasons").AsString().Nullable()
                  .WithColumn("Actors").AsString().Nullable()
                  .WithColumn("Ratings").AsString().Nullable()
                  .WithColumn("Genres").AsString().Nullable()
                  .WithColumn("Certification").AsString().Nullable()
                  .WithColumn("SortTitle").AsString().Nullable()
                  .WithColumn("QualityProfileId").AsInt32().Nullable()
                  .WithColumn("Tags").AsString().Nullable()
                  .WithColumn("Added").AsDateTimeOffset().Nullable()
                  .WithColumn("AddOptions").AsString().Nullable()
                  .WithColumn("OriginalLanguage").AsInt32().NotNullable()
                  .WithColumn("LastReleased").AsDateTimeOffset().Nullable()
                  .WithColumn("MonitorNewItems").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("Language").AsInt32().Nullable().WithDefaultValue(1)
                  .WithColumn("OriginalTitle").AsString().Nullable()
                  .WithColumn("CleanOriginalTitle").AsString().Nullable()
                  .WithColumn("SeasonType").AsString().Nullable().WithDefaultValue("official")
                  .WithColumn("SeasonTypes").AsString().Nullable().WithDefaultValue("[]")
                  .WithColumn("MalIds").AsString().NotNullable().WithDefaultValue("[]")
                  .WithColumn("AniListIds").AsString().NotNullable().WithDefaultValue("[]")
                  .WithColumn("OriginalCountry").AsString().Nullable()
                  .WithColumn("PendingPath").AsString().Nullable()
                  .WithColumn("CollectionStrategy").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("RevisionPreference").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("PinnedVersion").AsString().Nullable();
            Create.Index("IX_Series_CleanOriginalTitle").OnTable("Platforms").OnColumn("CleanOriginalTitle").Ascending();
            Create.Index("IX_Series_CleanTitle").OnTable("Platforms").OnColumn("CleanTitle").Ascending();
            Create.Index("IX_Series_Path").OnTable("Platforms").OnColumn("Path").Ascending();
            Create.Index("IX_Series_TitleSlug").OnTable("Platforms").OnColumn("TitleSlug").Ascending().WithOptions().Unique();
            Create.Index("IX_Series_TvdbId").OnTable("Platforms").OnColumn("CatalogId").Ascending().WithOptions().Unique();

            Create.TableForModel("QualityDefinitions")
                  .WithColumn("Quality").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().NotNullable();
            Create.Index("IX_QualityDefinitions_Title").OnTable("QualityDefinitions").OnColumn("Title").Ascending().WithOptions().Unique();
            Create.Index("IX_QualityDefinitions_Quality").OnTable("QualityDefinitions").OnColumn("Quality").Ascending().WithOptions().Unique();

            Create.TableForModel("QualityProfileQualityRanks")
                  .WithColumn("ProfileId").AsInt32().NotNullable()
                  .WithColumn("QualityId").AsInt32().NotNullable()
                  .WithColumn("Score").AsDouble().NotNullable();
            Create.Index("IX_QualityProfileQualityRanks_ProfileId_QualityId").OnTable("QualityProfileQualityRanks").OnColumn("ProfileId").Ascending().OnColumn("QualityId").Ascending().WithOptions().Unique();

            Create.TableForModel("QualityProfiles")
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Cutoff").AsInt32().NotNullable()
                  .WithColumn("Items").AsString().NotNullable()
                  .WithColumn("UpgradeAllowed").AsBoolean().Nullable()
                  .WithColumn("FormatItems").AsString().NotNullable().WithDefaultValue("[]")
                  .WithColumn("MinFormatScore").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("CutoffFormatScore").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("MinUpgradeFormatScore").AsInt32().NotNullable().WithDefaultValue(1);
            Create.Index("IX_QualityProfiles_Name").OnTable("QualityProfiles").OnColumn("Name").Ascending().WithOptions().Unique();

            Create.TableForModel("ReleaseProfiles")
                  .WithColumn("Required").AsString().Nullable()
                  .WithColumn("Ignored").AsString().Nullable()
                  .WithColumn("Tags").AsString().NotNullable()
                  .WithColumn("Enabled").AsBoolean().NotNullable()
                  .WithColumn("Name").AsString().Nullable()
                  .WithColumn("ExcludedTags").AsString().NotNullable()
                  .WithColumn("IndexerIds").AsString().NotNullable()
                  .WithColumn("AirDateRestriction").AsBoolean().NotNullable().WithDefaultValue(false)
                  .WithColumn("AirDateGracePeriod").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("AllowSeasonPackWithoutAllEpisodesAired").AsBoolean().NotNullable().WithDefaultValue(false);

            Create.TableForModel("RemotePathMappings")
                  .WithColumn("Host").AsString().NotNullable()
                  .WithColumn("RemotePath").AsString().NotNullable()
                  .WithColumn("LocalPath").AsString().NotNullable();

            Create.TableForModel("RomEntries")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("Title").AsString().NotNullable()
                  .WithColumn("CleanTitle").AsString().Nullable()
                  .WithColumn("Region").AsString().Nullable()
                  .WithColumn("Language").AsString().Nullable()
                  .WithColumn("Revision").AsString().Nullable()
                  .WithColumn("Hash").AsString().Nullable();
            Create.Index("IX_RomEntries_PlatformId").OnTable("RomEntries").OnColumn("PlatformId").Ascending();
            Create.Index("IX_RomEntries_Hash").OnTable("RomEntries").OnColumn("Hash").Ascending();
            Create.Index("IX_RomEntries_CleanTitle").OnTable("RomEntries").OnColumn("CleanTitle").Ascending();

            Create.TableForModel("RomFiles")
                  .WithColumn("PlatformId").AsInt32().NotNullable()
                  .WithColumn("Quality").AsString().NotNullable()
                  .WithColumn("Size").AsInt64().NotNullable()
                  .WithColumn("DateAdded").AsDateTimeOffset().NotNullable()
                  .WithColumn("RegionNumber").AsInt32().NotNullable()
                  .WithColumn("SceneName").AsString().Nullable()
                  .WithColumn("ReleaseGroup").AsString().Nullable()
                  .WithColumn("MediaInfo").AsString().Nullable()
                  .WithColumn("RelativePath").AsString().Nullable()
                  .WithColumn("OriginalFilePath").AsString().Nullable()
                  .WithColumn("Languages").AsString().NotNullable()
                  .WithColumn("IndexerFlags").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("ReleaseType").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("ReleaseHash").AsString().Nullable()
                  .WithColumn("ChdHash").AsString().Nullable();
            Create.Index("IX_EpisodeFiles_SeriesId").OnTable("RomFiles").OnColumn("PlatformId").Ascending();

            Create.TableForModel("RootFolders")
                  .WithColumn("Path").AsString().NotNullable();
            Create.Index("IX_RootFolders_Path").OnTable("RootFolders").OnColumn("Path").Ascending().WithOptions().Unique();

            Create.TableForModel("ScheduledTasks")
                  .WithColumn("TypeName").AsString().NotNullable()
                  .WithColumn("Interval").AsInt32().NotNullable()
                  .WithColumn("LastExecution").AsDateTimeOffset().NotNullable()
                  .WithColumn("LastStartTime").AsDateTimeOffset().Nullable();
            Create.Index("IX_ScheduledTasks_TypeName").OnTable("ScheduledTasks").OnColumn("TypeName").Ascending().WithOptions().Unique();

            Create.TableForModel("SubtitleFiles")
                  .WithColumn("SeriesId").AsInt32().NotNullable()
                  .WithColumn("SeasonNumber").AsInt32().NotNullable()
                  .WithColumn("EpisodeFileId").AsInt32().NotNullable()
                  .WithColumn("RelativePath").AsString().NotNullable()
                  .WithColumn("Extension").AsString().NotNullable()
                  .WithColumn("Added").AsDateTimeOffset().Nullable()
                  .WithColumn("LastUpdated").AsDateTimeOffset().NotNullable()
                  .WithColumn("Language").AsInt32().NotNullable()
                  .WithColumn("LanguageTags").AsString().Nullable()
                  .WithColumn("Title").AsString().Nullable()
                  .WithColumn("Copy").AsInt32().NotNullable().WithDefaultValue(0);

            Create.TableForModel("Tags")
                  .WithColumn("Label").AsString().NotNullable();
            Create.Index("IX_Tags_Label").OnTable("Tags").OnColumn("Label").Ascending().WithOptions().Unique();

            Create.TableForModel("Users")
                  .WithColumn("Identifier").AsString().NotNullable()
                  .WithColumn("Username").AsString().NotNullable()
                  .WithColumn("Password").AsString().NotNullable()
                  .WithColumn("Salt").AsString().Nullable()
                  .WithColumn("Iterations").AsInt32().Nullable();
            Create.Index("IX_Users_Username").OnTable("Users").OnColumn("Username").Ascending().WithOptions().Unique();
            Create.Index("IX_Users_Identifier").OnTable("Users").OnColumn("Identifier").Ascending().WithOptions().Unique();

            IfDatabase(ProcessorIdConstants.SQLite).Execute.Sql(
                "CREATE INDEX \"IX_History_QualityId\" ON \"History\" (json_extract(\"Quality\", '$.quality'));");
            IfDatabase(ProcessorIdConstants.PostgreSQL).Execute.Sql(
                "CREATE INDEX \"IX_History_QualityId\" ON \"History\" (((\"Quality\"::jsonb ->> 'quality')::int));");

            IfDatabase(ProcessorIdConstants.SQLite).Execute.Sql(
                "CREATE INDEX \"IX_EpisodeFiles_QualityId\" ON \"RomFiles\" (json_extract(\"Quality\", '$.quality'));");
            IfDatabase(ProcessorIdConstants.PostgreSQL).Execute.Sql(
                "CREATE INDEX \"IX_EpisodeFiles_QualityId\" ON \"RomFiles\" (((\"Quality\"::jsonb ->> 'quality')::int));");

            IfDatabase(ProcessorIdConstants.SQLite).Execute.Sql(
                "CREATE INDEX \"IX_Blocklist_QualityId\" ON \"Blocklist\" (json_extract(\"Quality\", '$.quality'));");
            IfDatabase(ProcessorIdConstants.PostgreSQL).Execute.Sql(
                "CREATE INDEX \"IX_Blocklist_QualityId\" ON \"Blocklist\" (((\"Quality\"::jsonb ->> 'quality')::int));");

            Insert.IntoTable("Config").Row(new
            {
                Key = "enablecompleteddownloadhandling",
                Value = "True"
            });

            Insert.IntoTable("DelayProfiles").Row(new
            {
                EnableUsenet = true,
                EnableTorrent = true,
                PreferredProtocol = 1,
                UsenetDelay = 0,
                TorrentDelay = 0,
                Order = int.MaxValue,
                Tags = "[]",
                BypassIfHighestQuality = true,
                BypassIfAboveCustomFormatScore = false,
                EnableHttp = true,
                HttpDelay = 0
            });
        }

        protected override void LogDbUpgrade()
        {
            Create.TableForModel("Logs")
                  .WithColumn("Message").AsString().NotNullable()
                  .WithColumn("Time").AsDateTimeOffset().NotNullable()
                  .WithColumn("Logger").AsString().NotNullable()
                  .WithColumn("Exception").AsString().Nullable()
                  .WithColumn("ExceptionType").AsString().Nullable()
                  .WithColumn("Level").AsString().NotNullable();
            Create.Index("IX_Logs_Time").OnTable("Logs").OnColumn("Time").Ascending();

            Create.TableForModel("UpdateHistory")
                  .WithColumn("Date").AsDateTimeOffset().NotNullable()
                  .WithColumn("Version").AsString().NotNullable()
                  .WithColumn("EventType").AsInt32().NotNullable();
            Create.Index("IX_UpdateHistory_Date").OnTable("UpdateHistory").OnColumn("Date").Ascending();
        }
    }
}
