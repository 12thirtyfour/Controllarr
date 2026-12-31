using Controllarr.Core.Datastore.Migration.Framework;
using FluentMigrator;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(248)]
    public class remove_tv_media_notifications : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Execute.Sql("DELETE FROM \"Notifications\" WHERE \"Implementation\" IN ('SynologyIndexer', 'Notifiarr', 'PlexClient', 'PlexServer', 'Xbmc', 'MediaBrowser', 'Emby', 'Trakt', 'Subgen')");
        }
    }
}
