using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(257)]
    public class add_dat_file_content_hash : NzbDroneMigrationBase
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
