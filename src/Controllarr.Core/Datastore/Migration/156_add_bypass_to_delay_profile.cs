using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(156)]
    public class add_bypass_to_delay_profile : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("DelayProfiles").AddColumn("BypassIfHighestQuality").AsBoolean().WithDefaultValue(false);

            // Set to true for existing Delay Profiles to keep behavior the same.
            Update.Table("DelayProfiles").Set(new { BypassIfHighestQuality = true }).AllRows();
        }
    }
}
