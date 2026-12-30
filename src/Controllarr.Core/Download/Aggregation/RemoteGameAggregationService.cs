using System;
using System.Collections.Generic;
using Controllarr.Core.Download.Aggregation.Aggregators;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.Download.Aggregation
{
    public interface IRemoteGameAggregationService
    {
        RemoteGame Augment(RemoteGame remoteEpisode);
    }

    public class RemoteGameAggregationService : IRemoteGameAggregationService
    {
        private readonly IEnumerable<IAggregateRemoteGame> _augmenters;
        private readonly Logger _logger;

        public RemoteGameAggregationService(IEnumerable<IAggregateRemoteGame> augmenters,
                                  Logger logger)
        {
            _augmenters = augmenters;
            _logger = logger;
        }

        public RemoteGame Augment(RemoteGame remoteEpisode)
        {
            if (remoteEpisode == null)
            {
                return null;
            }

            foreach (var augmenter in _augmenters)
            {
                try
                {
                    augmenter.Aggregate(remoteEpisode);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, ex.Message);
                }
            }

            return remoteEpisode;
        }
    }
}
