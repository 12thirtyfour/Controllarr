using System;
using System.Collections.Generic;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Notifications;
using Controllarr.Core.Platforms;
using Controllarr.Core.Validation;
using Controllarr.Test.Common;
using FluentAssertions;
using FluentValidation.Results;
using NUnit.Framework;

namespace Controllarr.Core.Test.NotificationTests
{
    [TestFixture]
    public class NotificationBaseFixture : TestBase
    {
        private class TestSetting : NotificationSettingsBase<TestSetting>
        {
            public override ControllarrValidationResult Validate()
            {
                return new ControllarrValidationResult();
            }
        }

        private class TestNotificationWithOnDownload : NotificationBase<TestSetting>
        {
            public override string Name => "TestNotification";
            public override string Link => "";

            public override ValidationResult Test()
            {
                throw new NotImplementedException();
            }

            public override void OnDownload(DownloadMessage downloadMessage)
            {
                TestLogger.Info("OnDownload was called");
            }
        }

        private class TestNotificationWithAllEvents : NotificationBase<TestSetting>
        {
            public override string Name => "TestNotification";
            public override string Link => "";

            public override ValidationResult Test()
            {
                throw new NotImplementedException();
            }

            public override void OnGrab(GrabMessage grabMessage)
            {
                TestLogger.Info("OnGrab was called");
            }

            public override void OnDownload(DownloadMessage message)
            {
                TestLogger.Info("OnDownload was called");
            }

            public override void OnRename(Platform series, List<RenamedRomFile> renamedFiles)
            {
                TestLogger.Info("OnRename was called");
            }

            public override void OnEpisodeFileDelete(GameDeleteMessage message)
            {
                TestLogger.Info("Game OnDelete was called");
            }

            public override void OnSeriesDelete(PlatformDeleteMessage deleteMessage)
            {
                TestLogger.Info("Platform OnDelete was called");
            }

            public override void OnHealthIssue(Controllarr.Core.HealthCheck.HealthCheck artist)
            {
                TestLogger.Info("OnHealthIssue was called");
            }

            public override void OnHealthRestored(Core.HealthCheck.HealthCheck healthCheck)
            {
                TestLogger.Info("OnHealthRestored was called");
            }

            public override void OnApplicationUpdate(ApplicationUpdateMessage updateMessage)
            {
                TestLogger.Info("OnApplicationUpdate was called");
            }

            public override void OnManualInteractionRequired(ManualInteractionRequiredMessage message)
            {
                TestLogger.Info("OnManualInteractionRequired was called");
            }

            public override void OnHashVerificationFailure(HashVerificationFailureMessage message)
            {
                TestLogger.Info("OnHashVerificationFailure was called");
            }

            public override void OnDatCatalogUpdate(DatCatalogUpdateMessage message)
            {
                TestLogger.Info("OnDatCatalogUpdate was called");
            }

            public override void OnDiscCompressionComplete(DiscCompressionCompleteMessage message)
            {
                TestLogger.Info("OnDiscCompressionComplete was called");
            }
        }

        private class TestNotificationWithNoEvents : NotificationBase<TestSetting>
        {
            public override string Name => "TestNotification";
            public override string Link => "";

            public override ValidationResult Test()
            {
                throw new NotImplementedException();
            }
        }

        [Test]
        public void should_support_OnUpgrade_should_link_to_OnDownload()
        {
            var notification = new TestNotificationWithOnDownload();

            notification.SupportsOnDownload.Should().BeTrue();
            notification.SupportsOnUpgrade.Should().BeTrue();

            notification.SupportsOnGrab.Should().BeFalse();
            notification.SupportsOnRename.Should().BeFalse();
        }

        [Test]
        public void should_support_all_if_implemented()
        {
            var notification = new TestNotificationWithAllEvents();

            notification.SupportsOnGrab.Should().BeTrue();
            notification.SupportsOnDownload.Should().BeTrue();
            notification.SupportsOnUpgrade.Should().BeTrue();
            notification.SupportsOnRename.Should().BeTrue();
            notification.SupportsOnPlatformDelete.Should().BeTrue();
            notification.SupportsOnRomFileDelete.Should().BeTrue();
            notification.SupportsOnRomFileDeleteForUpgrade.Should().BeTrue();
            notification.SupportsOnHealthIssue.Should().BeTrue();
            notification.SupportsOnHealthRestored.Should().BeTrue();
            notification.SupportsOnApplicationUpdate.Should().BeTrue();
            notification.SupportsOnManualInteractionRequired.Should().BeTrue();
            notification.SupportsOnHashVerificationFailure.Should().BeTrue();
            notification.SupportsOnDatCatalogUpdate.Should().BeTrue();
            notification.SupportsOnDiscCompressionComplete.Should().BeTrue();
        }

        [Test]
        public void should_support_none_if_none_are_implemented()
        {
            var notification = new TestNotificationWithNoEvents();

            notification.SupportsOnGrab.Should().BeFalse();
            notification.SupportsOnDownload.Should().BeFalse();
            notification.SupportsOnUpgrade.Should().BeFalse();
            notification.SupportsOnRename.Should().BeFalse();
            notification.SupportsOnPlatformDelete.Should().BeFalse();
            notification.SupportsOnRomFileDelete.Should().BeFalse();
            notification.SupportsOnRomFileDeleteForUpgrade.Should().BeFalse();
            notification.SupportsOnHealthIssue.Should().BeFalse();
            notification.SupportsOnHealthRestored.Should().BeFalse();
            notification.SupportsOnApplicationUpdate.Should().BeFalse();
            notification.SupportsOnManualInteractionRequired.Should().BeFalse();
            notification.SupportsOnHashVerificationFailure.Should().BeFalse();
            notification.SupportsOnDatCatalogUpdate.Should().BeFalse();
            notification.SupportsOnDiscCompressionComplete.Should().BeFalse();
        }
    }
}
