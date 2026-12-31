using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration;

[Migration(234)]
public class add_pending_path_to_series : ControllarrMigrationBase
{
    protected override void MainDbUpgrade()
    {
        Alter.Table("Series").AddColumn("PendingPath").AsString().Nullable();
    }
}
