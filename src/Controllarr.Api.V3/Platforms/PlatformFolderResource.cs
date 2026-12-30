using Controllarr.Core.Languages;

namespace Controllarr.Api.V3.Platforms
{
    public class PlatformFolderResource
    {
        public Language Language { get; set; }
        public string Folder { get; set; }
    }

    public class SeriesFolderResource : PlatformFolderResource
    {
    }
}
