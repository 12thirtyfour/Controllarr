using Controllarr.Core.Languages;
using Controllarr.Core.Qualities;

namespace Controllarr.Api.V5.Release;

public class ReleaseGrabResource
{
    public required string Guid { get; set; }
    public required int IndexerId { get; set; }
    public OverrideReleaseResource? Override { get; set; }
    public SearchInfoResource? SearchInfo { get; set; }
}

public class OverrideReleaseResource
{
    public int? PlatformId { get; set; }
    public List<int> GameIds { get; set; } = [];
    public int? DownloadClientId { get; set; }
    public QualityModel? Quality { get; set; }
    public List<Language> Languages { get; set; } = [];
}

public class SearchInfoResource
{
    public int? PlatformId { get; set; }
    public int? RegionNumber { get; set; }
    public int? GameId { get; set; }
}
