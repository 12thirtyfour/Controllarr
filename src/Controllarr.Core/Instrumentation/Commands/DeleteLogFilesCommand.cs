using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Instrumentation.Commands
{
    public class DeleteLogFilesCommand : Command
    {
        public override bool SendUpdatesToClient => true;
    }
}
