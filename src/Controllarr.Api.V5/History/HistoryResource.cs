using Controllarr.Api.V5.Games;
using Controllarr.Api.V5.Platforms;
using Controllarr.Core.History;
using Controllarr.Core.Languages;
using Controllarr.Core.Qualities;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.History;

public class HistoryResource : RestResource
{
    public int GameId { get; set; }
    public int PlatformId { get; set; }
    public required string SourceTitle { get; set; }
    public required List<Language> Languages { get; set; }
    public required QualityModel Quality { get; set; }
    public bool QualityCutoffNotMet { get; set; }
    public DateTime Date { get; set; }
    public string? DownloadId { get; set; }
    public GameHistoryEventType EventType { get; set; }
    public required Dictionary<string, string> Data { get; set; }
    public GameResource? Game { get; set; }
    public PlatformResource? Series { get; set; }
}

public static class HistoryResourceMapper
{
    public static HistoryResource ToResource(this GameHistory model)
    {
        return new HistoryResource
        {
            Id = model.Id,
            GameId = model.GameId,
            PlatformId = model.PlatformId,
            SourceTitle = model.SourceTitle,
            Languages = model.Languages,
            Quality = model.Quality,
            Date = model.Date,
            DownloadId = model.DownloadId,
            EventType = model.EventType,
            Data = model.Data
        };
    }
}
