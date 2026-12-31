using System;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation;
using Controllarr.Common.Network;
using Controllarr.Core.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using NLog;
using IPNetwork = System.Net.IPNetwork;

namespace Controllarr.Host
{
    public static class ForwardedHeadersConfigurator
    {
        private static readonly Logger Logger = ControllarrLogger.GetLogger(typeof(ForwardedHeadersConfigurator));

        public static void Configure(ForwardedHeadersOptions options, IConfigFileProvider configFileProvider)
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = null;

            var trustedNetworks = configFileProvider.TrustedNetworks;

            if (trustedNetworks.IsNullOrWhiteSpace())
            {
                return;
            }

            foreach (var entry in trustedNetworks.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (IPNetworkParser.TryParse(entry, out var address, out var prefixLength))
                {
                    options.KnownIPNetworks.Add(new IPNetwork(address, prefixLength));

                    Logger.Info("Trusting forwarded headers from {0}/{1}", address, prefixLength);
                }
                else
                {
                    Logger.Warn("Invalid trusted network '{0}', forwarded headers from it will not be trusted", entry);
                }
            }
        }
    }
}
