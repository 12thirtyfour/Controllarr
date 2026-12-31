using System;
using System.Collections.Generic;
using Controllarr.Core.Indexers;
using Controllarr.Core.Validation;

namespace Controllarr.Core.Test.IndexerTests
{
    public class TestIndexerSettings : IIndexerSettings
    {
        public ControllarrValidationResult Validate()
        {
            throw new NotImplementedException();
        }

        public string BaseUrl { get; set; }

        public IEnumerable<int> MultiLanguages { get; set; }
        public IEnumerable<int> FailDownloads { get; set; }
    }
}
