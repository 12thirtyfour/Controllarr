using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration;

[Migration(225)]
public class mediainfo_multiple_streams : NzbDroneMigrationBase
{
    protected override void MainDbUpgrade()
    {
    }
}
