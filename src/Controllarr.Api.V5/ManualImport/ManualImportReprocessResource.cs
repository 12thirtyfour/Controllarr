using Controllarr.Api.V5.Games;
using Controllarr.Core.Languages;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.ManualImport;

public class ManualImportReprocessResource : RestResource
{
    public string? Path { get; set; }
    public string? RelativePath { get; set; }
    public int SeriesId { get; set; }
    public int? SeasonNumber { get; set; }
    public List<EpisodeResource> Games { get; set; } = [];
    public List<int>? GameIds { get; set; }
    public QualityModel? Quality { get; set; }
    public List<Language> Languages { get; set; } = [];
    public string? ReleaseGroup { get; set; }
    public string? DownloadId { get; set; }
    public int IndexerFlags { get; set; }
    public ReleaseType ReleaseType { get; set; }
    public IEnumerable<ImportRejectionResource> Rejections { get; set; } = [];
}
