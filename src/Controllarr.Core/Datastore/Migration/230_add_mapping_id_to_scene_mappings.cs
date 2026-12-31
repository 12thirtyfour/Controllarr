using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(230)]
    public class add_mapping_id_to_scene_mappings : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("SceneMappings")
                 .AddColumn("MappingId").AsString().Nullable();
        }
    }
}
