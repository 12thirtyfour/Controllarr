using System.Collections.Generic;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.Platforms
{
    public class MultiplePlatformsFoundException : NzbDroneException
    {
        public List<Platform> Series { get; set; }

        public MultiplePlatformsFoundException(List<Platform> series, string message, params object[] args)
            : base(message, args)
        {
            Series = series;
        }
    }

    public class MultipleSeriesFoundException : MultiplePlatformsFoundException
    {
        public MultipleSeriesFoundException(List<Platform> series, string message, params object[] args)
            : base(series, message, args)
        {
        }
    }
}
