using System.Collections.Generic;
using System.Text.Json.Serialization;
using Controllarr.Common.Extensions;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Platforms.Commands
{
    public class RefreshPlatformCommand : Command
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int PlatformId
        {
            get => 0;
            set
            {
                if (PlatformIds.Empty())
                {
                    PlatformIds.Add(value);
                }
            }
        }

        public List<int> PlatformIds { get; set; }
        public bool IsNewSeries { get; set; }

        public RefreshPlatformCommand()
        {
            PlatformIds = new List<int>();
        }

        public RefreshPlatformCommand(List<int> platformIds, bool isNewSeries = false)
        {
            PlatformIds = platformIds;
            IsNewSeries = isNewSeries;
        }

        public RefreshPlatformCommand(int platformId, bool isNewSeries = false)
        {
            PlatformIds = new List<int> { platformId };
            IsNewSeries = isNewSeries;
        }

        public override bool SendUpdatesToClient => true;

        public override bool UpdateScheduledTask => PlatformIds.Empty();

        public override bool IsLongRunning => true;

        public override bool IsLibraryRefreshOrScan => true;

        public override string CompletionMessage => "Completed";
    }
}
