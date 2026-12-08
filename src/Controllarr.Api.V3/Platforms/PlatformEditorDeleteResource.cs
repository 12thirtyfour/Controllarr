using System.Collections.Generic;

namespace Controllarr.Api.V3.Platforms
{
    public class PlatformEditorDeleteResource
    {
        public List<int> SeriesIds { get; set; }
        public bool DeleteFiles { get; set; }
    }

    public class SeriesEditorDeleteResource : PlatformEditorDeleteResource
    {
    }
}
