using System.Linq;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MediaFiles.Triage;

namespace NzbDrone.Core.HealthCheck.Checks
{
    public class LibraryTriageCheck : HealthCheckBase
    {
        private readonly ILibraryTriageService _libraryTriageService;

        public LibraryTriageCheck(ILibraryTriageService libraryTriageService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _libraryTriageService = libraryTriageService;
        }

        public override HealthCheck Check()
        {
            var summary = _libraryTriageService?.GetGlobalSummary();
            if (summary == null || (summary.MisfiledCount == 0 && summary.DuplicateCount == 0 && summary.CorruptCount == 0))
            {
                return new HealthCheck(GetType());
            }

            var platformSamples = string.Join(
                ", ",
                summary.Platforms
                    .Where(p => p.MisfiledCount > 0 || p.DuplicateCount > 0 || p.CorruptCount > 0)
                    .Take(5)
                    .Select(p => p.PlatformTitle));

            var message = $"Library triage found {summary.MisfiledCount} misfiled, {summary.DuplicateCount} duplicate, and {summary.CorruptCount} corrupt unmapped file(s) across: {platformSamples}.";
            var severity = summary.CorruptCount > 0 ? HealthCheckResult.Warning : HealthCheckResult.Notice;

            return new HealthCheck(
                GetType(),
                severity,
                HealthCheckReason.LibraryTriageIssues,
                message);
        }
    }
}
