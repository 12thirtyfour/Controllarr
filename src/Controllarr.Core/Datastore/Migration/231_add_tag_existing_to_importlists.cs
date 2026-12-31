using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration;

[Migration(231)]
public class add_tag_existing_to_importlists : ControllarrMigrationBase
{
    protected override void MainDbUpgrade()
    {
        Alter.Table("ImportLists").AddColumn("TagExisting").AsBoolean().WithDefaultValue(false);
    }
}
