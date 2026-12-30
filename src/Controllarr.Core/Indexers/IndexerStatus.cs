using Controllarr.Core.Parser.Model;
using Controllarr.Core.ThingiProvider.Status;

namespace Controllarr.Core.Indexers
{
    public class IndexerStatus : ProviderStatusBase
    {
        public ReleaseInfo LastRssSyncReleaseInfo { get; set; }
    }
}
