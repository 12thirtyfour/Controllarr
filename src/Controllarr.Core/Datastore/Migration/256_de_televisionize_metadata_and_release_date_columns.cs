using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(256)]
    public class de_televisionize_metadata_and_release_date_columns : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            RenameColumnIfExists("Platforms", "TvdbId", "CatalogId");
            RenameColumnIfExists("Platforms", "FirstAired", "FirstReleased");
            RenameColumnIfExists("Platforms", "LastAired", "LastReleased");

            RenameColumnIfExists("Games", "TvdbId", "CatalogId");
            RenameColumnIfExists("Games", "AirDate", "ReleaseDate");
            RenameColumnIfExists("Games", "AirDateUtc", "ReleaseDateUtc");

            RenameColumnIfExists("ImportListExclusions", "TvdbId", "CatalogId");

            Execute.Sql("DROP INDEX IF EXISTS \"IX_Series_TvRageId\"");
            Execute.Sql("DROP INDEX IF EXISTS \"IX_Series_TvMazeId\"");
            Execute.Sql("DROP INDEX IF EXISTS \"IX_Series_TmdbId\"");
            Execute.Sql("DROP INDEX IF EXISTS \"IX_Platforms_TvRageId\"");
            Execute.Sql("DROP INDEX IF EXISTS \"IX_Platforms_TvMazeId\"");
            Execute.Sql("DROP INDEX IF EXISTS \"IX_Platforms_TmdbId\"");

            DropColumnIfExists("Platforms", "TvRageId");
            DropColumnIfExists("Platforms", "TvMazeId");
            DropColumnIfExists("Platforms", "ImdbId");
            DropColumnIfExists("Platforms", "TmdbId");
            DropColumnIfExists("Platforms", "Network");
            DropColumnIfExists("Platforms", "Runtime");
            DropColumnIfExists("Platforms", "AirTime");

            DropColumnIfExists("Games", "SceneSeasonNumber");
            DropColumnIfExists("Games", "SceneEpisodeNumber");
            DropColumnIfExists("Games", "SceneAbsoluteEpisodeNumber");
            DropColumnIfExists("Games", "UnverifiedSceneNumbering");
            DropColumnIfExists("Games", "Runtime");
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

        private void DropColumnIfExists(string table, string column)
        {
            if (Schema.Table(table).Exists() &&
                Schema.Table(table).Column(column).Exists())
            {
                Execute.Sql($"ALTER TABLE \"{table}\" DROP COLUMN \"{column}\"");
            }
        }
    }
}
