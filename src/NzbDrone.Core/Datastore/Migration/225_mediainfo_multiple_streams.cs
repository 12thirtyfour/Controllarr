using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration;

[Migration(225)]
public class mediainfo_multiple_streams : NzbDroneMigrationBase
{
    protected override void MainDbUpgrade()
    {
    }
}
