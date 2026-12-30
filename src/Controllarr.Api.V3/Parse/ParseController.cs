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

            var parsedEpisodeInfo = path.IsNotNullOrWhiteSpace() ? Parser.ParsePath(path) : Parser.ParseTitle(title);

            // Try to parse a season title if previous parsing failed and we're not dealing with a path.
            if (parsedEpisodeInfo == null && path.IsNullOrWhiteSpace())
            {
                parsedEpisodeInfo = Parser.ParseSeasonTitle(title);
            }

            if (parsedEpisodeInfo == null)
            {
                return new ParseResource
                {
                    Title = title
                };
            }

            var remoteEpisode = _parsingService.Map(parsedEpisodeInfo, 0, 0, null);

            if (remoteEpisode != null)
            {
                _aggregationService.Augment(remoteEpisode);

                return new ParseResource
                {
                    Title = title,
                    ParsedEpisodeInfo = remoteEpisode.ParsedEpisodeInfo.ToResource(),
                    Series = remoteEpisode.Series.ToResource(),
                    Episodes = remoteEpisode.Episodes.ToResource(),
                    Languages = remoteEpisode.Languages
                };
            }
            else
            {
                return new ParseResource
                {
                    Title = title,
                    ParsedEpisodeInfo = parsedEpisodeInfo.ToResource()
                };
            }
        }
    }
}
