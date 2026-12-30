using Controllarr.Core.Datastore;
using Controllarr.Core.Languages;

namespace Controllarr.Core.Platforms
{
    public class PlatformTranslation : ModelBase
    {
        public int PlatformId { get; set; }
        public Language Language { get; set; }
        public string Title { get; set; }
        public string CleanTitle { get; set; }
        public string Overview { get; set; }
    }
}
