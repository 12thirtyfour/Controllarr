using System.Collections.Generic;
using Controllarr.Api.V3.Games;
using Controllarr.Api.V3.Platforms;
using Controllarr.Core.Languages;
using Controllarr.Http.REST;

namespace Controllarr.Api.V3.Parse
{
    public class ParseResource : RestResource
    {
        public string Title { get; set; }
        public ParsedEpisodeInfoResource ParsedGameInfo { get; set; }
        public PlatformResource Series { get; set; }
        public List<GameResource> Episodes { get; set; }
        public List<Language> Languages { get; set; }
    }
}
