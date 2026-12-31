using System.Collections.Generic;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Platforms
{
    public class MultiplePlatformsFoundException : ControllarrException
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
