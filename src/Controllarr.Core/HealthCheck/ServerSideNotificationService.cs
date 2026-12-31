using Controllarr.Common.Cloud;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Localization;
using NLog;

namespace Controllarr.Core.HealthCheck
{
    public class ServerSideNotificationService : HealthCheckBase
    {
        private readonly IHttpClient _client;
        private readonly IControllarrCloudRequestBuilder _cloudRequestBuilder;
        private readonly IConfigFileProvider _configFileProvider;
        private readonly Logger _logger;

        public ServerSideNotificationService(IHttpClient client, IControllarrCloudRequestBuilder cloudRequestBuilder, IConfigFileProvider configFileProvider, ILocalizationService localizationService, Logger logger)
            : base(localizationService)
        {
            _client = client;
            _cloudRequestBuilder = cloudRequestBuilder;
            _configFileProvider = configFileProvider;
            _logger = logger;
        }

        public override HealthCheck Check()
        {
            // Server-side cloud notifications (services.controllarr.dev) are disabled until a Controllarr cloud endpoint is hosted.
            return new HealthCheck(GetType());
        }
    }

    public class ServerNotificationResponse
    {
        public HealthCheckResult Type { get; set; }
        public string Message { get; set; }
        public string WikiUrl { get; set; }
    }
}
