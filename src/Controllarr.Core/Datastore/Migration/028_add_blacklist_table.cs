using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(28)]
    public class add_blacklist_table : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("Blacklist")
                .WithColumn("SeriesId").AsInt32()
                .WithColumn("EpisodeIds").AsString()
                .WithColumn("SourceTitle").AsString()
                .WithColumn("Quality").AsString()
                .WithColumn("Date").AsDateTime();
        }
    }
}
