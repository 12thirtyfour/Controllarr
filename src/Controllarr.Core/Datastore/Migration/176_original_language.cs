using Controllarr.Core.Datastore.Migration.Framework;
using Controllarr.Core.Languages;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(176)]
    public class original_language : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Series")
                .AddColumn("OriginalLanguage").AsInt32().WithDefaultValue((int)Language.English);
        }
    }
}
