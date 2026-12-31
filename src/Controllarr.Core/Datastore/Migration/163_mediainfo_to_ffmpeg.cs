using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(163)]
    public class mediainfo_to_ffmpeg : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
        }
    }
}
