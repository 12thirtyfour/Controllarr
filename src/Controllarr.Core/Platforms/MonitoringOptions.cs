using Controllarr.Core.Datastore;

namespace Controllarr.Core.Platforms
{
    public class MonitoringOptions : IEmbeddedDocument
    {
        public bool IgnoreEpisodesWithFiles { get; set; }
        public bool IgnoreGamesWithFiles { get => IgnoreEpisodesWithFiles; set => IgnoreEpisodesWithFiles = value; }
        public bool IgnoreEpisodesWithoutFiles { get; set; }
        public bool IgnoreGamesWithoutFiles { get => IgnoreEpisodesWithoutFiles; set => IgnoreEpisodesWithoutFiles = value; }
        public MonitorTypes Monitor { get; set; }
    }

    public enum MonitorTypes
    {
        Unknown = 0,
        All = 1,
        Missing = 3,
        None = 12,
        Skip = 13,
        DefaultRegion = 14,
        AllRetail = 15,
        NonRetail = 16
    }

    public enum NewItemMonitorTypes
    {
        All,
        None
    }
}
