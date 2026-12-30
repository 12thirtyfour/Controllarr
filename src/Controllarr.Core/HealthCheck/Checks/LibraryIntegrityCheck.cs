using System.Linq;
using Controllarr.Core.Localization;
using Controllarr.Core.MediaFiles;

namespace Controllarr.Core.HealthCheck.Checks
{
    public class LibraryIntegrityCheck : HealthCheckBase
    {
        private readonly ILibraryIntegrityService _libraryIntegrityService;

        public LibraryIntegrityCheck(ILibraryIntegrityService libraryIntegrityService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _libraryIntegrityService = libraryIntegrityService;
        }

        public override HealthCheck Check()
        {
            var report = _libraryIntegrityService?.LastReport;
            if (report == null || (report.CorruptedCount == 0 && report.MissingCount == 0))
            {
                return new HealthCheck(GetType());
            }

            var samples = string.Join("; ", report.Issues.Take(5).Select(i => i.FullPath));
            var message = $"Library integrity check found {report.CorruptedCount} corrupted/hash-mismatched file(s) and {report.MissingCount} missing file(s). Sample(s): {samples}";

            return new HealthCheck(
                GetType(),
                HealthCheckResult.Warning,
                HealthCheckReason.LibraryIntegrityIssues,
                message);
        }
    }
}
