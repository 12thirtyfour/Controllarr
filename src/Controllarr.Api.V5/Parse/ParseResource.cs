using Controllarr.Api.V5.Games;
using Controllarr.Api.V5.Platforms;
using Controllarr.Api.V5.Release;
using Controllarr.Core.Languages;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.Parse;

public class ParseResource : RestResource
{
    public string? Title { get; set; }
    public ParsedEpisodeInfoResource? ParsedGameInfo { get; set; }
    public SeriesResource? Series { get; set; }
    public List<EpisodeResource>? Games { get; set; }
    public List<Language>? Languages { get; set; }
}
