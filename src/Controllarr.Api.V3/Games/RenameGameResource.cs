using System.Collections.Generic;
using System.Linq;
using Controllarr.Http.REST;

namespace Controllarr.Api.V3.Games
{
    public class RenameGameResource : RestResource
    {
        public int PlatformId { get; set; }
        public int RegionNumber { get; set; }
        public List<int> GameNumbers { get; set; }
        public int RomFileId { get; set; }
        public string ExistingPath { get; set; }
        public string NewPath { get; set; }
    }

    public class RenameEpisodeResource : RenameGameResource
    {
    }

    public static class RenameGameResourceMapper
    {
        public static RenameEpisodeResource ToResource(this Controllarr.Core.MediaFiles.RenameRomFilePreview model)
        {
            if (model == null)
            {
                return null;
            }

            return new RenameEpisodeResource
            {
                Id = model.RomFileId,
                PlatformId = model.PlatformId,
                RegionNumber = model.RegionNumber,
                GameNumbers = model.GameNumbers.ToList(),
                RomFileId = model.RomFileId,
                ExistingPath = model.ExistingPath,
                NewPath = model.NewPath
            };
        }

        public static List<RenameEpisodeResource> ToResource(this IEnumerable<Controllarr.Core.MediaFiles.RenameRomFilePreview> models)
        {
            return models.Select(ToResource).ToList();
        }
    }
}
