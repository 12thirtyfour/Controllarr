using Controllarr.Api.V5.Platforms;
using Controllarr.Core.Indexers;
using Controllarr.Core.Languages;
using Controllarr.Core.Qualities;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.Blocklist;

public class BlocklistResource : RestResource
{
    public int PlatformId { get; set; }
    public required List<int> GameIds { get; set; }
    public required string SourceTitle { get; set; }
    public required List<Language> Languages { get; set; }
    public required QualityModel Quality { get; set; }
    public DateTime Date { get; set; }
    public DownloadProtocol Protocol { get; set; }
    public string? Indexer { get; set; }
    public string? Message { get; set; }
    public string? Source { get; set; }

    public required PlatformResource Series { get; set; }
}

public static class BlocklistResourceMapper
{
    public static BlocklistResource MapToResource(this Controllarr.Core.Blocklisting.Blocklist model)
    {
        return new BlocklistResource
        {
            Id = model.Id,
            PlatformId = model.PlatformId,
            GameIds = model.GameIds,
            SourceTitle = model.SourceTitle,
            Languages = model.Languages,
            Quality = model.Quality,
            Date = model.Date,
            Protocol = model.Protocol,
            Indexer = model.Indexer,
            Message = model.Message,
            Source = model.Source,
            Series = model.Platform.ToResource()
        };
    }
}
