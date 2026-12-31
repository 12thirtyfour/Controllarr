using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(94)]
    public class add_tvmazeid : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Series").AddColumn("TvMazeId").AsInt32().WithDefaultValue(0);
            Create.Index().OnTable("Series").OnColumn("TvMazeId");
        }
    }
}
