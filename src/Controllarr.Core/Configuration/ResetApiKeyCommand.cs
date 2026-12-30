using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Configuration
{
    public class ResetApiKeyCommand : Command
    {
        public override bool SendUpdatesToClient => true;
    }
}
