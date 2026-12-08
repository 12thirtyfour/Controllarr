using Controllarr.Api.V5.CustomFormats;
using Controllarr.Api.V5.Games;
using Controllarr.Api.V5.Platforms;
using Controllarr.Http.REST;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.History;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Qualities;

namespace Controllarr.Api.V5.History;

public class HistoryResource : RestResource
{
    public int GameId { get; set; }
    public int SeriesId { get; set; }
    public required string SourceTitle { get; set; }
    public required List<Language> Languages { get; set; }
    public required QualityModel Quality { get; set; }
    public required List<CustomFormatResource> CustomFormats { get; set; }
    public int CustomFormatScore { get; set; }
    public bool QualityCutoffNotMet { get; set; }
    public DateTime Date { get; set; }
    public string? DownloadId { get; set; }
    public GameHistoryEventType EventType { get; set; }
    public required Dictionary<string, string> Data { get; set; }
    public EpisodeResource? Game { get; set; }
    public SeriesResource? Series { get; set; }
}

public static class HistoryResourceMapper
{
    public static HistoryResource ToResource(this GameHistory model, ICustomFormatCalculationService formatCalculator)
    {
        var customFormats = formatCalculator.ParseCustomFormat(model, model.Platform);
        var customFormatScore = model.Platform.QualityProfile.Value.CalculateCustomFormatScore(customFormats);

        return new HistoryResource
        {
            Id = model.Id,
            GameId = model.GameId,
            SeriesId = model.PlatformId,
            SourceTitle = model.SourceTitle,
            Languages = model.Languages,
            Quality = model.Quality,
            CustomFormats = customFormats.ToResource(false),
            CustomFormatScore = customFormatScore,
            Date = model.Date,
            DownloadId = model.DownloadId,
            EventType = model.EventType,
            Data = model.Data
        };
    }
}
