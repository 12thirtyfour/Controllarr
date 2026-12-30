using Controllarr.Api.V5.Games;
using Controllarr.Api.V5.Platforms;
using Controllarr.Api.V5.Release;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download.Aggregation;
using Controllarr.Core.Parser;
using Controllarr.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Parse;

[V5ApiController]
public class ParseController : Controller
{
    private readonly IParsingService _parsingService;
    private readonly IRemoteGameAggregationService _aggregationService;

    public ParseController(IParsingService parsingService,
                           IRemoteGameAggregationService aggregationService)
    {
        _parsingService = parsingService;
        _aggregationService = aggregationService;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<ParseResource> Parse(string? title, string? path)
    {
        if (title.IsNullOrWhiteSpace())
        {
            return TypedResults.Ok(new ParseResource
            {
                Title = title
            });
        }

        var parsedEpisodeInfo = path.IsNotNullOrWhiteSpace() ? Parser.ParsePath(path) : Parser.ParseTitle(title);

        // Try to parse a season title if previous parsing failed and we're not dealing with a path.
        if (parsedEpisodeInfo == null && path.IsNullOrWhiteSpace())
        {
            parsedEpisodeInfo = Parser.ParseSeasonTitle(title);
        }

        if (parsedEpisodeInfo == null)
        {
            return TypedResults.Ok(new ParseResource
            {
                Title = title
            });
        }

        var remoteEpisode = _parsingService.Map(parsedEpisodeInfo, 0, 0, null);

        if (remoteEpisode != null)
        {
            _aggregationService.Augment(remoteEpisode);

            return TypedResults.Ok(new ParseResource
            {
                Title = title,
                ParsedGameInfo = remoteEpisode.ParsedEpisodeInfo.ToResource(),
                Series = remoteEpisode.Series?.ToResource(),
                Games = remoteEpisode.Episodes.ToResource(),
                Languages = remoteEpisode.Languages
            });
        }
        else
        {
            return TypedResults.Ok(new ParseResource
            {
                Title = title,
                ParsedGameInfo = parsedEpisodeInfo.ToResource()
            });
        }
    }
}
