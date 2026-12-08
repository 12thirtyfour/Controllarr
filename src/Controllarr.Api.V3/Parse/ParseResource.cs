using System.Collections.Generic;
using Controllarr.Api.V3.CustomFormats;
using Controllarr.Api.V3.Games;
using Controllarr.Api.V3.Platforms;
using Controllarr.Http.REST;
using NzbDrone.Core.Languages;

namespace Controllarr.Api.V3.Parse
{
    public class ParseResource : RestResource
    {
        public string Title { get; set; }
        public ParsedEpisodeInfoResource ParsedEpisodeInfo { get; set; }
        public SeriesResource Series { get; set; }
        public List<EpisodeResource> Episodes { get; set; }
        public List<Language> Languages { get; set; }
        public List<CustomFormatResource> CustomFormats { get; set; }
        public int CustomFormatScore { get; set; }
    }
}
