using Controllarr.Api.V5.CustomFormats;
using Controllarr.Api.V5.Games;
using Controllarr.Api.V5.Platforms;
using Controllarr.Api.V5.Release;
using Controllarr.Http.REST;
using NzbDrone.Core.Languages;

namespace Controllarr.Api.V5.Parse;

public class ParseResource : RestResource
{
    public string? Title { get; set; }
    public ParsedEpisodeInfoResource? ParsedGameInfo { get; set; }
    public SeriesResource? Series { get; set; }
    public List<EpisodeResource>? Games { get; set; }
    public List<Language>? Languages { get; set; }
    public List<CustomFormatResource>? CustomFormats { get; set; }
    public int CustomFormatScore { get; set; }
}
