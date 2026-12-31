using System;
using System.Linq;
using Controllarr.Core.Localization;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Triage;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.HealthCheck.Checks
{
    public class LibraryTriageCheck : HealthCheckBase
    {
        private readonly ILibraryTriageService _libraryTriageService;
        private readonly IManageCommandQueue _commandQueueManager;

        public LibraryTriageCheck(
            ILibraryTriageService libraryTriageService,
            ILocalizationService localizationService,
            IManageCommandQueue commandQueueManager = null)
            : base(localizationService)
        {
            _libraryTriageService = libraryTriageService;
            _commandQueueManager = commandQueueManager;
        }

        public override HealthCheck Check()
        {
            var activeCommands = _commandQueueManager?.GetStarted();
            if (activeCommands != null && activeCommands.Any(c =>
                    c != null &&
                    (c.Body is SmartLibraryImportCommand ||
                     string.Equals(c.Name, "SmartLibraryImport", StringComparison.OrdinalIgnoreCase))))
            {
                return new HealthCheck(GetType());
            }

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

            var message = $"Library triage found {summary.MisfiledCount} misfiled, {summary.DuplicateCount} duplicate, and {summary.CorruptCount} corrupt/incomplete file(s) across: {platformSamples}.";
            var severity = summary.CorruptCount > 0 ? HealthCheckResult.Warning : HealthCheckResult.Notice;

            return new HealthCheck(
                GetType(),
                severity,
                HealthCheckReason.LibraryTriageIssues,
                message);
        }
    }
}
