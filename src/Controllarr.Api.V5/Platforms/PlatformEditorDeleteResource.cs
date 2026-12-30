namespace Controllarr.Api.V5.Platforms;

public class PlatformEditorDeleteResource
{
    public List<int> PlatformIds { get; set; } = [];
    public bool DeleteFiles { get; set; }
}

public class SeriesEditorDeleteResource : PlatformEditorDeleteResource
{
}
