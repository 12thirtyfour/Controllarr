using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(195)]
    public class parse_language_tags_from_existing_subtitle_files : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
        }
    }
}
