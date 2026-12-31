using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(245)]
    public class create_import_folders : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("ImportFolders")
                  .WithColumn("Path").AsString().Unique();
        }
    }
}
