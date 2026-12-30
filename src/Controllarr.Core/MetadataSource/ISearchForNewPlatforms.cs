using System.Collections.Generic;
using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MetadataSource
{
    public interface ISearchForNewPlatforms
    {
        List<Platform> SearchForNewSeries(string title, Language language);
        List<Platform> GetAllPlatforms(Language language);
    }
}
