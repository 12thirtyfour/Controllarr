using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(247)]
    public class add_dat_entries_sha256_index : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (Schema.Table("DatEntries").Exists() &&
                Schema.Table("DatEntries").Column("Sha256").Exists() &&
                !Schema.Table("DatEntries").Index("IX_DatEntries_Sha256").Exists())
            {
                Create.Index("IX_DatEntries_Sha256").OnTable("DatEntries").OnColumn("Sha256");
            }
        }
    }
}
