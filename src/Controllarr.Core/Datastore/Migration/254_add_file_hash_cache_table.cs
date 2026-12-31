using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(254)]
    public class add_file_hash_cache_table : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (!Schema.Table("FileHashCache").Exists())
            {
                Create.TableForModel("FileHashCache")
                    .WithColumn("FilePath").AsString().NotNullable().Unique()
                    .WithColumn("FileLength").AsInt64().NotNullable()
                    .WithColumn("LastWriteTicks").AsInt64().NotNullable()
                    .WithColumn("IncludedSha256").AsBoolean().NotNullable().WithDefaultValue(false)
                    .WithColumn("HashesJson").AsString().NotNullable()
                    .WithColumn("UpdatedAt").AsDateTime().NotNullable();
            }
        }
    }
}
