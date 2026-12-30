using System;
using System.Collections.Generic;
using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MetadataSource
{
    public interface IProvidePlatformInfo
    {
        Tuple<Platform, List<Platforms.Game>> GetSeriesInfo(int catalogId, Language language, string seasonType);
    }
}
