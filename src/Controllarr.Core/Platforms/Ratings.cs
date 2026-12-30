using Controllarr.Core.Datastore;

namespace Controllarr.Core.Platforms
{
    public class Ratings : IEmbeddedDocument
    {
        public int Votes { get; set; }
        public decimal Value { get; set; }
    }
}
