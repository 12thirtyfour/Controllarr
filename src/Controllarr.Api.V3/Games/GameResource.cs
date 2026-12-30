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
        public int SeriesId { get; set; }
        public int CatalogId { get; set; }
        public int EpisodeFileId { get; set; }
        public int SeasonNumber { get; set; }
        public int EpisodeNumber { get; set; }
        public int PlatformId { get => SeriesId; set => SeriesId = value; }
        public int RomFileId { get => EpisodeFileId; set => EpisodeFileId = value; }
        public int RegionNumber { get => SeasonNumber; set => SeasonNumber = value; }
        public int GameNumber { get => EpisodeNumber; set => EpisodeNumber = value; }
        public string Title { get; set; }
        public string ReleaseDate { get; set; }
        public DateTime? ReleaseDateUtc { get; set; }
        public int? AbsoluteGameNumber { get => AbsoluteEpisodeNumber; set => AbsoluteEpisodeNumber = value; }
        public DateTime? LastSearchTime { get; set; }
        public int Runtime { get; set; }
        public string FinaleType { get; set; }
        public string Overview { get; set; }
        public EpisodeFileResource EpisodeFile { get; set; }
        public bool HasFile { get; set; }
        public bool Monitored { get; set; }
        public int? AbsoluteEpisodeNumber { get; set; }
        public int? SceneAbsoluteEpisodeNumber { get; set; }
        public int? SceneEpisodeNumber { get; set; }
        public int? SceneSeasonNumber { get; set; }
        public SeriesResource Series { get; set; }
        public List<MediaCover> Images { get; set; }

        // Hiding this so people don't think its usable (only used to set the initial state)
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        [SwaggerIgnore]
        public bool Grabbed { get; set; }
    }

    public class EpisodeResource : GameResource
    {
    }

    public static class GameResourceMapper
    {
        public static EpisodeResource ToResource(this Game model)
        {
            if (model == null)
            {
                return null;
            }

            return new EpisodeResource
            {
                Id = model.Id,

                SeriesId = model.PlatformId,
                CatalogId = model.CatalogId,
                EpisodeFileId = model.RomFileId,
                SeasonNumber = model.RegionNumber,
                EpisodeNumber = model.GameNumber,
                Title = model.Title,
                ReleaseDate = model.ReleaseDate,
                ReleaseDateUtc = model.ReleaseDateUtc,
                FinaleType = model.FinaleType,
                Overview = model.Overview,
                LastSearchTime = model.LastSearchTime,

                // EpisodeFile

                HasFile = model.HasFile,
                Monitored = model.Monitored,
                AbsoluteEpisodeNumber = model.AbsoluteGameNumber,

                // Series = model.Series.MapToResource(),
            };
        }

        public static List<EpisodeResource> ToResource(this IEnumerable<Game> models)
        {
            if (models == null)
            {
                return null;
            }

            return models.Select(ToResource).ToList();
        }
    }
}
