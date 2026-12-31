using System;
using System.Collections.Generic;
using Controllarr.Core.Indexers;
using Controllarr.Core.Validation;

namespace Controllarr.Core.Test.Download.DownloadClientTests.TorrentClientBaseTests
{
    public class TestTorrentIndexerSettings : ITorrentIndexerSettings
    {
        public ControllarrValidationResult Validate()
        {
            throw new NotImplementedException();
        }

        public string BaseUrl { get; set; }

        public IEnumerable<int> MultiLanguages { get; set; }
        public IEnumerable<int> FailDownloads { get; set; }

        public int MinimumSeeders { get; set; }
        public SeedCriteriaSettings SeedCriteria { get; set; }
        public bool RejectBlocklistedTorrentHashesWhileGrabbing { get; set; }
        public bool RejectTorrentFilesWithBlockedExtensionsWhileGrabbing { get; set; }
    }
}
