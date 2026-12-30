using Controllarr.Api.V3.Games;
using Controllarr.Api.V3.Platforms;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download.Aggregation;
using Controllarr.Core.Parser;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Parse
{
    [V3ApiController]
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
        public ParseResource Parse(string title, string path)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return null;
            }

            var parsedGameInfo = path.IsNotNullOrWhiteSpace() ? Parser.ParsePath(path) : Parser.ParseTitle(title);

            // Try to parse a season title if previous parsing failed and we're not dealing with a path.
            if (parsedGameInfo == null && path.IsNullOrWhiteSpace())
            {
                parsedGameInfo = Parser.ParseSeasonTitle(title);
            }

            if (parsedGameInfo == null)
            {
                return new ParseResource
                {
                    Title = title
                };
            }

            var remoteGame = _parsingService.Map(parsedGameInfo, 0, 0, null);

            if (remoteGame != null)
            {
                _aggregationService.Augment(remoteGame);

                return new ParseResource
                {
                    Title = title,
                    ParsedGameInfo = remoteGame.ParsedGameInfo.ToResource(),
                    Series = remoteGame.Series.ToResource(),
                    Episodes = remoteGame.Episodes.ToResource(),
                    Languages = remoteGame.Languages
                };
            }
            else
            {
                return new ParseResource
                {
                    Title = title,
                    ParsedGameInfo = parsedGameInfo.ToResource()
                };
            }
        }
    }
}
