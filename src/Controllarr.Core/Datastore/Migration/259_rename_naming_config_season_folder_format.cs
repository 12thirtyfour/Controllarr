using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(259)]
    public class rename_naming_config_season_folder_format : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (Schema.Table("NamingConfig").Exists() &&
                Schema.Table("NamingConfig").Column("SeasonFolderFormat").Exists() &&
                !Schema.Table("NamingConfig").Column("RegionFolderFormat").Exists())
            {
                Execute.Sql("ALTER TABLE \"NamingConfig\" RENAME COLUMN \"SeasonFolderFormat\" TO \"RegionFolderFormat\"");
            }
        }
    }
}
