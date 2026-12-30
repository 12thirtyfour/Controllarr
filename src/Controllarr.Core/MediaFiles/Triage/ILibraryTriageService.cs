using System.Collections.Generic;

namespace Controllarr.Core.MediaFiles.Triage
{
    public interface ILibraryTriageService
    {
        LibraryTriageScanResult ScanPlatform(int platformId, bool includeIgnored = false);
        LibraryTriageGlobalSummary GetGlobalSummary(bool forceRefresh = false);
        LibraryTriageActionResult MoveFilesToPlatform(int sourcePlatformId, int targetPlatformId, List<string> filePaths);
        LibraryTriageActionResult AddPlatformAndMoveFiles(int sourcePlatformId, string targetPlatformSlug, List<string> filePaths);
        LibraryTriageActionResult AutoMoveMisfiled(int sourcePlatformId, List<string> filePaths = null);
        LibraryTriageActionResult DeleteFiles(int platformId, List<string> filePaths);
        LibraryTriageActionResult SetIgnored(int platformId, List<string> filePaths, bool ignored);
    }
}
