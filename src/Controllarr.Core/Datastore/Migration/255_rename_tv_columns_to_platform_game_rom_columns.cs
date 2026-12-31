using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(255)]
    public class rename_tv_columns_to_platform_game_rom_columns : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            RenameColumnIfExists("Platforms", "SeasonFolder", "RegionFolder");

            RenameColumnIfExists("PlatformTranslations", "SeriesId", "PlatformId");

            RenameColumnIfExists("Games", "SeriesId", "PlatformId");
            RenameColumnIfExists("Games", "EpisodeFileId", "RomFileId");
            RenameColumnIfExists("Games", "SeasonNumber", "RegionNumber");
            RenameColumnIfExists("Games", "EpisodeNumber", "GameNumber");
            RenameColumnIfExists("Games", "AbsoluteEpisodeNumber", "AbsoluteGameNumber");

            RenameColumnIfExists("RomFiles", "SeriesId", "PlatformId");
            RenameColumnIfExists("RomFiles", "SeasonNumber", "RegionNumber");

            RenameColumnIfExists("History", "SeriesId", "PlatformId");
            RenameColumnIfExists("History", "EpisodeId", "GameId");

            RenameColumnIfExists("Blocklist", "SeriesId", "PlatformId");
            RenameColumnIfExists("Blocklist", "EpisodeIds", "GameIds");

            RenameColumnIfExists("DownloadHistory", "SeriesId", "PlatformId");

            RenameColumnIfExists("PendingReleases", "SeriesId", "PlatformId");

            RenameColumnIfExists("MetadataFiles", "SeriesId", "PlatformId");
            RenameColumnIfExists("MetadataFiles", "EpisodeFileId", "RomFileId");
            RenameColumnIfExists("MetadataFiles", "SeasonNumber", "RegionNumber");

            RenameColumnIfExists("ExtraFiles", "SeriesId", "PlatformId");
            RenameColumnIfExists("ExtraFiles", "EpisodeFileId", "RomFileId");
            RenameColumnIfExists("ExtraFiles", "SeasonNumber", "RegionNumber");

            RenameColumnIfExists("ImportLists", "SeasonFolder", "RegionFolder");
        }

        private void RenameColumnIfExists(string table, string oldColumn, string newColumn)
        {
            if (Schema.Table(table).Exists() &&
                Schema.Table(table).Column(oldColumn).Exists() &&
                !Schema.Table(table).Column(newColumn).Exists())
            {
                Execute.Sql($"ALTER TABLE \"{table}\" RENAME COLUMN \"{oldColumn}\" TO \"{newColumn}\"");
            }
        }
    }
}
