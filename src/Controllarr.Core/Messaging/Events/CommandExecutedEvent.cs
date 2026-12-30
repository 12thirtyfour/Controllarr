using Controllarr.Common.Messaging;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Messaging.Events
{
    public class CommandExecutedEvent : IEvent
    {
        public CommandModel Command { get; private set; }

        public CommandExecutedEvent(CommandModel command)
        {
            Command = command;
        }
    }
}
