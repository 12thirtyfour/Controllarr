using System.Collections.Generic;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MetadataSource
{
    public interface ISearchForNewPlatforms
    {
        List<Platform> SearchForNewSeries(string title, Language language);
        List<Platform> GetAllPlatforms(Language language);
    }
}
