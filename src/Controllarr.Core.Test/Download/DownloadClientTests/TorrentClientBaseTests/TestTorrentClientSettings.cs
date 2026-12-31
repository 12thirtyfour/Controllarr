using Controllarr.Core.Download.Clients;
using Controllarr.Core.Validation;

namespace Controllarr.Core.Test.Download.DownloadClientTests.TorrentClientBaseTests
{
    public class TestTorrentClientSettings : DownloadClientSettingsBase<TestTorrentClientSettings>
    {
        public override ControllarrValidationResult Validate() => new();
    }
}
