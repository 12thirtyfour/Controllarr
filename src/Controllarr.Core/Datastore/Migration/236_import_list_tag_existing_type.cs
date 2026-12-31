using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(236)]
    public class import_list_tag_existing_type : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            IfDatabase(ProcessorIdConstants.SQLite).Alter.Table("ImportLists").AlterColumn("TagExisting").AsInt32().NotNullable().WithDefaultValue(0);

            IfDatabase(ProcessorIdConstants.PostgreSQL).Execute.Sql(
                "ALTER TABLE \"ImportLists\" ALTER COLUMN \"TagExisting\" DROP DEFAULT, " +
                "ALTER COLUMN \"TagExisting\" TYPE integer USING \"TagExisting\"::integer, " +
                "ALTER COLUMN \"TagExisting\" SET DEFAULT 0, " +
                "ALTER COLUMN \"TagExisting\" SET NOT NULL;");
        }
    }
}
