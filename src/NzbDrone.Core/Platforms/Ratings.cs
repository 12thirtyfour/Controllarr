using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Platforms
{
    public class Ratings : IEmbeddedDocument
    {
        public int Votes { get; set; }
        public decimal Value { get; set; }
    }
}
