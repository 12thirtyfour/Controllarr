using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(257)]
    public class add_dat_file_content_hash : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (!Schema.Table("DatFiles").Column("ContentHash").Exists())
            {
                Alter.Table("DatFiles").AddColumn("ContentHash").AsString().Nullable();
            }
        }
    }
}
