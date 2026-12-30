using Controllarr.Common.Composition;
using Controllarr.Common.Serializer;
using Controllarr.Core.Datastore.Events;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.ProgressMessaging;
using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Controllarr.Http.Validation;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Debouncer = Controllarr.Common.TPL.Debouncer;

namespace Controllarr.Api.V5.Commands;

[V5ApiController]
public class CommandController : RestControllerWithSignalR<CommandResource, CommandModel>, IHandle<CommandUpdatedEvent>
{
    private readonly IManageCommandQueue _commandQueueManager;
    private readonly KnownTypes _knownTypes;
    private readonly Debouncer _debouncer;
    private readonly Dictionary<int, CommandResource> _pendingUpdates;

    private readonly CommandPriorityComparer _commandPriorityComparer = new();

    public CommandController(IManageCommandQueue commandQueueManager,
                         IBroadcastSignalRMessage signalRBroadcaster,
                         KnownTypes knownTypes)
        : base(signalRBroadcaster)
    {
        _commandQueueManager = commandQueueManager;
        _knownTypes = knownTypes;

        _debouncer = new Debouncer(SendUpdates, TimeSpan.FromSeconds(0.1));
        _pendingUpdates = new Dictionary<int, CommandResource>();

        PostValidator.RuleFor(c => c.Name).NotBlank();
    }

    protected override CommandResource GetResourceById(int id)
    {
        return _commandQueueManager.Get(id).ToResource();
    }

    [RestPostById]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Results<Created<CommandResource>, NotFound> StartCommand([FromBody] CommandResource commandResource)
    {
        var commandType =
            _knownTypes.GetImplementations(typeof(Command))
                           .Single(c => c.Name.Replace("Command", "")
                                         .Equals(commandResource.Name, StringComparison.InvariantCultureIgnoreCase));

        Request.Body.Seek(0, SeekOrigin.Begin);
        using (var reader = new StreamReader(Request.Body))
        {
            var body = reader.ReadToEnd();
            var command = STJson.Deserialize(body, commandType) as Command;

            if (command == null)
            {
                throw new BadRequestException("Invalid command body");
            }

            command.SuppressMessages = !command.SendUpdatesToClient;
            command.SendUpdatesToClient = true;
            command.ClientUserAgent = Request.Headers["UserAgent"];

            var trackedCommand = _commandQueueManager.Push(command, commandResource.Priority, CommandTrigger.Manual);

            return TypedCreated(trackedCommand.Id);
        }
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<CommandResource>> GetStartedCommands()
    {
        return TypedResults.Ok(_commandQueueManager.All()
            .OrderBy(c => c.Status, _commandPriorityComparer)
            .ThenByDescending(c => c.Priority)
            .ToResource());
    }

    [RestDeleteById]
    public NoContent CancelCommand(int id)
    {
        _commandQueueManager.Cancel(id);

        return TypedResults.NoContent();
    }

    [NonAction]
    public void Handle(CommandUpdatedEvent message)
    {
        if (message.Command.Body.SendUpdatesToClient)
        {
            lock (_pendingUpdates)
            {
                _pendingUpdates[message.Command.Id] = message.Command.ToResource();
            }

            _debouncer.Execute();
        }
    }

    private void SendUpdates()
    {
        lock (_pendingUpdates)
        {
            var pendingUpdates = _pendingUpdates.Values.ToArray();
            _pendingUpdates.Clear();

            foreach (var pendingUpdate in pendingUpdates)
            {
                BroadcastResourceChange(ModelAction.Updated, pendingUpdate);

                if (pendingUpdate.Name == typeof(MessagingCleanupCommand).Name.Replace("Command", "") &&
                    pendingUpdate.Status == CommandStatus.Completed)
                {
                    BroadcastResourceChange(ModelAction.Sync);
                }
            }
        }
    }
}
