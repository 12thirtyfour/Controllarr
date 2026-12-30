using Controllarr.Core.Annotations;

namespace Controllarr.Core.Notifications
{
    public enum MetadataLinkType
    {
        [FieldOption(Label = "Game Catalog")]
        GameCatalog = 1,

        [FieldOption(Label = "TheGamesDB")]
        TheGamesDb = 2
    }
}
