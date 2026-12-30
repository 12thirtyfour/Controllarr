using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Blocklisting
{
    public class ClearBlocklistCommand : Command
    {
        public override bool SendUpdatesToClient => true;
    }
}
