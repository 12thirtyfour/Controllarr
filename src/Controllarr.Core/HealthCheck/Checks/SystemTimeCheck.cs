using System;
using Controllarr.Common.Cloud;
using Controllarr.Common.Http;
using Controllarr.Core.Localization;
using NLog;

namespace Controllarr.Core.HealthCheck.Checks
{
    public class SystemTimeCheck : HealthCheckBase
    {
        private readonly IHttpClient _client;
        private readonly IHttpRequestBuilderFactory _cloudRequestBuilder;
        private readonly Logger _logger;

        public SystemTimeCheck(IHttpClient client, IControllarrCloudRequestBuilder cloudRequestBuilder, Logger logger, ILocalizationService localizationService)
            : base(localizationService)
        {
            _client = client;
            _cloudRequestBuilder = cloudRequestBuilder.Services;
            _logger = logger;
        }

        public override HealthCheck Check()
        {
            // Cloud time verification (services.controllarr.dev/time) is disabled until a Controllarr cloud endpoint is hosted.
            return new HealthCheck(GetType());
        }
    }

    public class ServiceTimeResponse
    {
        public DateTime DateTimeUtc { get; set; }
    }
}
