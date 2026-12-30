using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Instrumentation.Commands
{
    public class DeleteUpdateLogFilesCommand : Command
    {
        public override bool SendUpdatesToClient => true;
    }
}
