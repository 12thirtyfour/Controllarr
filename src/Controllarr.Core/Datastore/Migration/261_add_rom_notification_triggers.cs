using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(261)]
    public class add_rom_notification_triggers : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Notifications")
                 .AddColumn("OnHashVerificationFailure").AsBoolean().WithDefaultValue(false)
                 .AddColumn("OnDatCatalogUpdate").AsBoolean().WithDefaultValue(false)
                 .AddColumn("OnDiscCompressionComplete").AsBoolean().WithDefaultValue(false);
        }
    }
}
