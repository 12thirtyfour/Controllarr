using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(246)]
    public class update_snes_sort_title : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (Schema.Table("Platforms").Exists())
            {
                Execute.Sql("UPDATE \"Platforms\" SET \"SortTitle\" = 'nintendo super entertainment system' WHERE \"TvdbId\" = 1003 OR \"TitleSlug\" = 'snes' OR LOWER(\"Title\") = 'super nintendo entertainment system'");
            }
        }
    }
}
