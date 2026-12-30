using Controllarr.Common.Messaging;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.ProgressMessaging
{
    public class CommandUpdatedEvent : IEvent
    {
        public CommandModel Command { get; set; }

        public CommandUpdatedEvent(CommandModel command)
        {
            Command = command;
        }
    }
}
