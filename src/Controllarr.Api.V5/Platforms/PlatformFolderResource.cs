using Controllarr.Core.Languages;

namespace Controllarr.Api.V5.Platforms;

public class PlatformFolderResource
{
    public required Language Language { get; set; }
    public required string Folder { get; set; }
}

public class SeriesFolderResource : PlatformFolderResource
{
}
