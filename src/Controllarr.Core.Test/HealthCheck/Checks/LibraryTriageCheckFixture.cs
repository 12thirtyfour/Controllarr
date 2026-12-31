using System.Collections.Generic;
using Controllarr.Core.HealthCheck;
using Controllarr.Core.HealthCheck.Checks;
using Controllarr.Core.Localization;
using Controllarr.Core.MediaFiles.Triage;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Test.Framework;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class LibraryTriageCheckFixture : CoreTest<LibraryTriageCheck>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ILocalizationService>()
                .Setup(s => s.GetLocalizedString(It.IsAny<string>()))
                .Returns("Triage Warning");
        }

        [Test]
        public void should_return_ok_when_smart_library_import_is_running()
        {
            Mocker.GetMock<IManageCommandQueue>()
                .Setup(q => q.GetStarted())
                .Returns(new List<CommandModel>
                {
                    new CommandModel { Name = "SmartLibraryImport" }
                });

            Subject.Check().ShouldBeOk();

            Mocker.GetMock<ILibraryTriageService>()
                .Verify(s => s.GetGlobalSummary(), Times.Never());
        }

        [Test]
        public void should_return_warning_when_triage_finds_corrupt_files_and_no_import_running()
        {
            Mocker.GetMock<IManageCommandQueue>()
                .Setup(q => q.GetStarted())
                .Returns(new List<CommandModel>());

            Mocker.GetMock<ILibraryTriageService>()
                .Setup(s => s.GetGlobalSummary())
                .Returns(new LibraryTriageGlobalSummary
                {
                    CorruptCount = 2,
                    Platforms = new List<LibraryTriagePlatformSummary>
                    {
                        new LibraryTriagePlatformSummary
                        {
                            PlatformTitle = "Sega Dreamcast",
                            CorruptCount = 2
                        }
                    }
                });

            Subject.Check().ShouldBeWarning();
        }
    }
}
