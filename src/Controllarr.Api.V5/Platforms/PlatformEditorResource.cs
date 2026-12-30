using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;

namespace Controllarr.Api.V5.Platforms;

public class PlatformEditorResource
{
    public List<int> PlatformIds { get; set; } = [];
    public bool? Monitored { get; set; }
    public NewItemMonitorTypes? MonitorNewItems { get; set; }
    public int? QualityProfileId { get; set; }
    public Language? Language { get; set; }
    public SeriesTypes? SeriesType { get; set; }
    public Controllarr.Core.Games.CollectionStrategy? CollectionStrategy { get; set; }
    public Controllarr.Core.Games.RevisionPreference? RevisionPreference { get; set; }
    public bool? RegionFolder { get; set; }
    public string? RootFolderPath { get; set; }
    public List<int> Tags { get; set; } = [];
    public ApplyTags ApplyTags { get; set; }
    public bool MoveFiles { get; set; }
    public bool DeleteFiles { get; set; }
}

public class SeriesEditorResource : PlatformEditorResource
{
}
