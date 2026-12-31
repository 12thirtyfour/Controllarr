using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(11)]
    public class remove_ignored : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Delete.Column("Ignored").FromTable("Seasons");
            Delete.Column("Ignored").FromTable("Episodes");
        }
    }
}
