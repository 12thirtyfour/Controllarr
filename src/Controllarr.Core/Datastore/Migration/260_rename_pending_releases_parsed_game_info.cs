using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(260)]
    public class rename_pending_releases_parsed_game_info : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (Schema.Table("PendingReleases").Exists() &&
                Schema.Table("PendingReleases").Column("ParsedEpisodeInfo").Exists() &&
                !Schema.Table("PendingReleases").Column("ParsedGameInfo").Exists())
            {
                Execute.Sql("ALTER TABLE \"PendingReleases\" RENAME COLUMN \"ParsedEpisodeInfo\" TO \"ParsedGameInfo\"");
            }
        }
    }
}
