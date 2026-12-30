using System.Collections.Generic;
using System.Linq;
using Controllarr.Http.REST;

namespace Controllarr.Api.V3.Games
{
    public class RenameGameResource : RestResource
    {
        public int SeriesId { get; set; }
        public int SeasonNumber { get; set; }
        public List<int> EpisodeNumbers { get; set; }
        public int EpisodeFileId { get; set; }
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
                Id = model.EpisodeFileId,
                SeriesId = model.SeriesId,
                SeasonNumber = model.SeasonNumber,
                EpisodeNumbers = model.EpisodeNumbers.ToList(),
                EpisodeFileId = model.EpisodeFileId,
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
