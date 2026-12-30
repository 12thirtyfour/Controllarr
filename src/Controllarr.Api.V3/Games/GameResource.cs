using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Controllarr.Api.V3.Platforms;
using Controllarr.Api.V3.RomFiles;
using Controllarr.Core.MediaCover;
using Controllarr.Core.Platforms;
using Controllarr.Http.REST;
using Swashbuckle.AspNetCore.Annotations;

namespace Controllarr.Api.V3.Games
{
    public class GameResource : RestResource
    {
        public int PlatformId { get; set; }
        public int CatalogId { get; set; }
        public int RomFileId { get; set; }
        public int RegionNumber { get; set; }
        public int GameNumber { get; set; }
        public string Title { get; set; }
        public string ReleaseDate { get; set; }
        public DateTime? ReleaseDateUtc { get; set; }
        public int? AbsoluteGameNumber { get => AbsoluteEpisodeNumber; set => AbsoluteEpisodeNumber = value; }
        public DateTime? LastSearchTime { get; set; }
        public int Runtime { get; set; }
        public string FinaleType { get; set; }
        public string Overview { get; set; }
        public RomFileResource RomFile { get; set; }
        public bool HasFile { get; set; }
        public bool Monitored { get; set; }
        public int? AbsoluteEpisodeNumber { get; set; }
        public int? SceneAbsoluteEpisodeNumber { get; set; }
        public int? SceneEpisodeNumber { get; set; }
        public int? SceneSeasonNumber { get; set; }
        public PlatformResource Series { get; set; }
        public List<MediaCover> Images { get; set; }

        // Hiding this so people don't think its usable (only used to set the initial state)
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        [SwaggerIgnore]
        public bool Grabbed { get; set; }
    }

    public static class GameResourceMapper
    {
        public static GameResource ToResource(this Game model)
        {
            if (model == null)
            {
                return null;
            }

            return new GameResource
            {
                Id = model.Id,

                PlatformId = model.PlatformId,
                CatalogId = model.CatalogId,
                RomFileId = model.RomFileId,
                RegionNumber = model.RegionNumber,
                GameNumber = model.GameNumber,
                Title = model.Title,
                ReleaseDate = model.ReleaseDate,
                ReleaseDateUtc = model.ReleaseDateUtc,
                FinaleType = model.FinaleType,
                Overview = model.Overview,
                LastSearchTime = model.LastSearchTime,

                // RomFile

                HasFile = model.HasFile,
                Monitored = model.Monitored,
                AbsoluteEpisodeNumber = model.AbsoluteGameNumber,

                // Series = model.Series.MapToResource(),
            };
        }

        public static List<GameResource> ToResource(this IEnumerable<Game> models)
        {
            if (models == null)
            {
                return null;
            }

            return models.Select(ToResource).ToList();
        }
    }
}
