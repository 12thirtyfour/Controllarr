using Controllarr.Core.Configuration;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.Settings;

public class DownloadClientSettingsResource : RestResource
{
    public string? DownloadClientWorkingFolders { get; set; }
    public bool EnableCompletedDownloadHandling { get; set; }
    public int MaxConcurrentImports { get; set; }
    public bool AutoRedownloadFailed { get; set; }
    public bool AutoRedownloadFailedFromInteractiveSearch { get; set; }
}

public static class DownloadClientSettingsResourceMapper
{
    public static DownloadClientSettingsResource ToResource(IConfigService model)
    {
        return new DownloadClientSettingsResource
        {
            DownloadClientWorkingFolders = model.DownloadClientWorkingFolders,
            EnableCompletedDownloadHandling = model.EnableCompletedDownloadHandling,
            MaxConcurrentImports = model.MaxConcurrentImports,
            AutoRedownloadFailed = model.AutoRedownloadFailed,
            AutoRedownloadFailedFromInteractiveSearch = model.AutoRedownloadFailedFromInteractiveSearch
        };
    }
}
