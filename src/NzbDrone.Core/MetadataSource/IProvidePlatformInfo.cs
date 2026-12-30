using System;
using System.Collections.Generic;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MetadataSource
{
    public interface IProvidePlatformInfo
    {
        Tuple<Platform, List<Platforms.Game>> GetSeriesInfo(int catalogId, Language language, string seasonType);
    }
}
