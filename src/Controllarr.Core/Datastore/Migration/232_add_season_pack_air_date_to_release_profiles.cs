using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration;

[Migration(232)]
public class add_season_pack_air_date_to_release_profiles : ControllarrMigrationBase
{
    protected override void MainDbUpgrade()
    {
        Alter.Table("ReleaseProfiles").AddColumn("AllowSeasonPackWithoutAllEpisodesAired").AsBoolean().WithDefaultValue(false);
    }
}
