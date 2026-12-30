using System.Text.Json.Serialization;
using Controllarr.Api.V5.Platforms;
using Controllarr.Api.V5.RomFiles;
using Controllarr.Core.MediaCover;
using Controllarr.Core.Platforms;
using Controllarr.Http.REST;
using Swashbuckle.AspNetCore.Annotations;

namespace Controllarr.Api.V5.Games
{
    public class GameResource : RestResource
    {
        public int SeriesId { get; set; }
        public int CatalogId { get; set; }
        public int RomFileId { get; set; }
        public int SeasonNumber { get; set; }
        public int PlatformId { get => SeriesId; set => SeriesId = value; }
        public int EpisodeFileId { get => RomFileId; set => RomFileId = value; }
        public int RegionNumber { get => SeasonNumber; set => SeasonNumber = value; }
        public int EpisodeNumber { get => GameNumber; set => GameNumber = value; }
        public int GameNumber { get; set; }
        public string? Title { get; set; }
        public string? ReleaseDate { get; set; }
        public DateTime? ReleaseDateUtc { get; set; }
        public int? AbsoluteEpisodeNumber { get => AbsoluteGameNumber; set => AbsoluteGameNumber = value; }
        public DateTime? LastSearchTime { get; set; }
        public int Runtime { get; set; }
        public string? FinaleType { get; set; }
        public string? Overview { get; set; }
        public EpisodeFileResource? RomFile { get; set; }
        public bool HasFile { get; set; }
        public bool Monitored { get; set; }
        public int? AbsoluteGameNumber { get; set; }
        public int? SceneAbsoluteGameNumber { get; set; }
        public int? SceneGameNumber { get; set; }
        public int? SceneSeasonNumber { get; set; }
        public DateTime? EndTime { get; set; }
        public DateTime? GrabDate { get; set; }
        public SeriesResource? Series { get; set; }
        public List<MediaCover>? Images { get; set; }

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
            return new EpisodeResource
            {
                Id = model.Id,

                SeriesId = model.PlatformId,
                CatalogId = model.CatalogId,
                RomFileId = model.RomFileId,
                SeasonNumber = model.RegionNumber,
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
                AbsoluteGameNumber = model.AbsoluteGameNumber,

                // Series = model.Series.MapToResource(),
            };
        }

        public static List<EpisodeResource> ToResource(this IEnumerable<Game> models)
        {
            return models.Select(ToResource).ToList();
        }
    }
}
