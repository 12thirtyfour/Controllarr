using Controllarr.Common.Extensions;
using Controllarr.Core.Datastore.Events;
using Controllarr.Core.Jobs;
using Controllarr.Core.Messaging.Events;
using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.System.Tasks;

[V5ApiController("system/task")]
public class TaskController : RestControllerWithSignalR<TaskResource, ScheduledTask>, IHandle<CommandExecutedEvent>
{
    private readonly ITaskManager _taskManager;

    public TaskController(ITaskManager taskManager, IBroadcastSignalRMessage broadcastSignalRMessage)
        : base(broadcastSignalRMessage)
    {
        _taskManager = taskManager;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<TaskResource>> GetAll()
    {
        return TypedResults.Ok(_taskManager.GetAll()
                               .Select(ConvertToResource)
                               .OrderBy(t => t.Name)
                               .ToList());
    }

    protected override TaskResource? GetResourceById(int id)
    {
        var task = _taskManager.GetAll()
                               .SingleOrDefault(t => t.Id == id);

        return task == null ? null : ConvertToResource(task);
    }

    private static TaskResource ConvertToResource(ScheduledTask scheduledTask)
    {
        var taskName = scheduledTask.TypeName.Split('.').Last().Replace("Command", "");

        return new TaskResource
        {
            Id = scheduledTask.Id,
            Name = taskName == "RefreshPlatform" ? "Refresh Platforms" : taskName.SplitCamelCase(),
            TaskName = taskName,
            Interval = scheduledTask.Interval,
            LastExecution = scheduledTask.LastExecution,
            LastStartTime = scheduledTask.LastStartTime,
            NextExecution = scheduledTask.LastExecution.AddMinutes(scheduledTask.Interval),
            LastDuration = scheduledTask.LastExecution - scheduledTask.LastStartTime
        };
    }

    [NonAction]
    public void Handle(CommandExecutedEvent message)
    {
        BroadcastResourceChange(ModelAction.Sync);
    }
}
