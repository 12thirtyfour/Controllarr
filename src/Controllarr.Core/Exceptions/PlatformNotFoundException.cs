using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Exceptions
{
    public class PlatformNotFoundException : ControllarrException
    {
        public int CatalogId { get; set; }

        public PlatformNotFoundException(int catalogId)
            : base(string.Format("Platform or game with catalog ID {0} was not found in the metadata catalog.", catalogId))
        {
            CatalogId = catalogId;
        }

        public PlatformNotFoundException(int catalogId, string message, params object[] args)
            : base(message, args)
        {
            CatalogId = catalogId;
        }

        public PlatformNotFoundException(int catalogId, string message)
            : base(message)
        {
            CatalogId = catalogId;
        }
    }

    public class SeriesNotFoundException : PlatformNotFoundException
    {
        public SeriesNotFoundException(int catalogId)
            : base(catalogId)
        {
        }

        public SeriesNotFoundException(int catalogId, string message, params object[] args)
            : base(catalogId, message, args)
        {
        }

        public SeriesNotFoundException(int catalogId, string message)
            : base(catalogId, message)
        {
        }
    }
}
