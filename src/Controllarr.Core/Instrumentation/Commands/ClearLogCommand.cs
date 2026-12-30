using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Instrumentation.Commands
{
    public class ClearLogCommand : Command
    {
        public override bool SendUpdatesToClient => true;
    }
}
