using System.Collections.Generic;
using Controllarr.Common.Extensions;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Notifications;

public static class NotificationMetadataLinkGenerator
{
    public static List<NotificationMetadataLink> GenerateLinks(Platform series, IEnumerable<int> metadataLinks)
    {
        var links = new List<NotificationMetadataLink>();

        if (series == null)
        {
            return links;
        }

        foreach (var link in metadataLinks)
        {
            var linkType = (MetadataLinkType)link;

            if (linkType == MetadataLinkType.GameCatalog && (series.CatalogId > 0 || series.TitleSlug.IsNotNullOrWhiteSpace()))
            {
                links.Add(new NotificationMetadataLink(MetadataLinkType.GameCatalog, "Game Catalog", "https://www.igdb.com/"));
            }

            if (linkType == MetadataLinkType.TheGamesDb && (series.CatalogId > 0 || series.TitleSlug.IsNotNullOrWhiteSpace()))
            {
                links.Add(new NotificationMetadataLink(MetadataLinkType.TheGamesDb, "TheGamesDB", "https://thegamesdb.net/"));
            }
        }

        return links;
    }
}
