using System;
using System.Collections.Generic;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MetadataSource
{
    public interface IProvidePlatformInfo
    {
        Tuple<Platform, List<Platforms.Game>> GetSeriesInfo(int tvdbSeriesId, Language language, string seasonType);
    }
}
