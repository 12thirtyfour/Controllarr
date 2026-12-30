using Controllarr.Core.Authentication;
using Controllarr.Core.Configuration;
using Controllarr.Core.HealthCheck.Checks;
using Controllarr.Core.Localization;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class AllowedHostsCheckFixture : CoreTest<AllowedHostsCheck>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ILocalizationService>()
                  .Setup(s => s.GetLocalizedString(It.IsAny<string>()))
                  .Returns("Some Warning Message");

            GivenAllowedHosts(string.Empty);
            GivenAuthenticationRequired(AuthenticationRequiredType.Enabled);
        }

        private void GivenAllowedHosts(string allowedHosts)
        {
            Mocker.GetMock<IConfigFileProvider>()
                  .SetupGet(s => s.AllowedHosts)
                  .Returns(allowedHosts);
        }

        private void GivenAuthenticationRequired(AuthenticationRequiredType required)
        {
            Mocker.GetMock<IConfigFileProvider>()
                  .SetupGet(s => s.AuthenticationRequired)
                  .Returns(required);
        }

        [Test]
        public void should_return_ok_when_authentication_is_required()
        {
            Subject.Check().ShouldBeOk();
        }

        [Test]
        public void should_return_warning_when_authentication_is_not_required_for_local_addresses()
        {
            GivenAuthenticationRequired(AuthenticationRequiredType.DisabledForLocalAddresses);

            Subject.Check().ShouldBeWarning();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_return_ok_when_allowed_hosts_is_configured()
        {
            GivenAllowedHosts("controllarr.local");
            GivenAuthenticationRequired(AuthenticationRequiredType.DisabledForLocalAddresses);

            Subject.Check().ShouldBeOk();
        }

        [TestCase("*")]
        [TestCase("*, controllarr.local")]
        [TestCase("controllarr.local; *")]
        public void should_return_warning_when_allowed_hosts_contains_wildcard(string allowedHosts)
        {
            GivenAllowedHosts(allowedHosts);
            GivenAuthenticationRequired(AuthenticationRequiredType.DisabledForLocalAddresses);

            Subject.Check().ShouldBeWarning();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_return_warning_when_allowed_hosts_is_whitespace()
        {
            GivenAllowedHosts(" , ");
            GivenAuthenticationRequired(AuthenticationRequiredType.DisabledForLocalAddresses);

            Subject.Check().ShouldBeWarning();

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
