using System.Collections.Generic;
using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.Dat.Commands
{
    public class UpdateDatCatalogsCommand : Command
    {
        public List<int> PlatformCatalogIds { get; set; } = new List<int>();
        public bool AllPlatforms { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool IsLongRunning => true;
        public override bool BlocksLibraryRefresh => true;
    }
}
