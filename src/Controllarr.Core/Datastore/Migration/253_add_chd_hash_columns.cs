using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(253)]
    public class add_chd_hash_columns : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (Schema.Table("DatEntries").Exists())
            {
                if (!Schema.Table("DatEntries").Column("ChdSha1").Exists())
                {
                    Alter.Table("DatEntries").AddColumn("ChdSha1").AsString().Nullable();
                }

                if (!Schema.Table("DatEntries").Index("IX_DatEntries_ChdSha1").Exists())
                {
                    Create.Index("IX_DatEntries_ChdSha1").OnTable("DatEntries").OnColumn("ChdSha1");
                }
            }

            if (Schema.Table("RomFiles").Exists() &&
                !Schema.Table("RomFiles").Column("ChdHash").Exists())
            {
                Alter.Table("RomFiles").AddColumn("ChdHash").AsString().Nullable();
            }
        }
    }
}
