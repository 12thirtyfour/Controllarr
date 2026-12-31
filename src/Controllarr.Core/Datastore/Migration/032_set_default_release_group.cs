using System;
using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(32)]
    public class set_default_release_group : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Update.Table("EpisodeFiles").Set(new { ReleaseGroup = "DRONE" }).Where(new { ReleaseGroup = DBNull.Value });
        }
    }
}
