using System;
using System.Net.Http;
using System.Net.Sockets;
using Controllarr.Common.Cloud;
using Controllarr.Common.Http;
using Controllarr.Common.Serializer;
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
            try
            {
                var request = _cloudRequestBuilder.Create()
                    .Resource("/time")
                    .Build();

                var response = _client.Execute(request);
                var result = Json.Deserialize<ServiceTimeResponse>(response.Content);
                var systemTime = DateTime.UtcNow;

                // +/- more than 1 day
                if (Math.Abs(result.DateTimeUtc.Subtract(systemTime).TotalDays) >= 1)
                {
                    _logger.Error("System time mismatch. SystemTime: {0} Expected Time: {1}. Update system time", systemTime, result.DateTimeUtc);
                    return new HealthCheck(GetType(),
                        HealthCheckResult.Error,
                        HealthCheckReason.SystemTime,
                        _localizationService.GetLocalizedString("SystemTimeHealthCheckMessage"),
                        "#system-time-off");
                }
            }
            catch (HttpRequestException e)
            {
                _logger.Debug(e, "Unable to verify system time");
            }
            catch (SocketException e)
            {
                _logger.Debug(e, "Unable to verify system time");
            }
            catch (Exception e)
            {
                _logger.Warn(e, "Unable to verify system time");
            }

            return new HealthCheck(GetType());
        }
    }

    public class ServiceTimeResponse
    {
        public DateTime DateTimeUtc { get; set; }
    }
}
