using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Housekeeping
{
    public class HousekeepingCommand : Command
    {
        public override bool IsExclusive => true;
    }
}
