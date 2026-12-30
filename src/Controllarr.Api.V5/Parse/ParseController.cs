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

        var parsedGameInfo = path.IsNotNullOrWhiteSpace() ? Parser.ParsePath(path) : Parser.ParseTitle(title);

        // Try to parse a season title if previous parsing failed and we're not dealing with a path.
        if (parsedGameInfo == null && path.IsNullOrWhiteSpace())
        {
            parsedGameInfo = Parser.ParseSeasonTitle(title);
        }

        if (parsedGameInfo == null)
        {
            return TypedResults.Ok(new ParseResource
            {
                Title = title
            });
        }

        var remoteGame = _parsingService.Map(parsedGameInfo, 0, 0, null);

        if (remoteGame != null)
        {
            _aggregationService.Augment(remoteGame);

            return TypedResults.Ok(new ParseResource
            {
                Title = title,
                ParsedGameInfo = remoteGame.ParsedGameInfo.ToResource(),
                Series = remoteGame.Series?.ToResource(),
                Games = remoteGame.Episodes.ToResource(),
                Languages = remoteGame.Languages
            });
        }
        else
        {
            return TypedResults.Ok(new ParseResource
            {
                Title = title,
                ParsedGameInfo = parsedGameInfo.ToResource()
            });
        }
    }
}
