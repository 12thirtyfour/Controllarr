using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(163)]
    public class mediainfo_to_ffmpeg : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
        }
    }
}
