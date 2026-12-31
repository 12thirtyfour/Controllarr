using Controllarr.Common.Cloud;
using Controllarr.Common.Http;
using Controllarr.Core.HealthCheck.Checks;
using Controllarr.Core.Localization;
using Controllarr.Core.Test.Framework;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class SystemTimeCheckFixture : CoreTest<SystemTimeCheck>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IControllarrCloudRequestBuilder>(new ControllarrCloudRequestBuilder());

            Mocker.GetMock<ILocalizationService>()
                .Setup(s => s.GetLocalizedString(It.IsAny<string>()))
                .Returns("Some Warning Message");
        }

        [Test]
        public void should_return_ok_without_calling_cloud_endpoint()
        {
            Subject.Check().ShouldBeOk();

            Mocker.GetMock<IHttpClient>()
                .Verify(s => s.Execute(It.IsAny<HttpRequest>()), Times.Never());
        }
    }
}
