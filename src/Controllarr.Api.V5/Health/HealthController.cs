using Controllarr.Core.Datastore.Events;
using Controllarr.Core.HealthCheck;
using Controllarr.Core.Messaging.Events;
using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Health;

[V5ApiController]
public class HealthController : RestControllerWithSignalR<HealthResource, HealthCheck>,
                            IHandle<HealthCheckCompleteEvent>
{
    private readonly IHealthCheckService _healthCheckService;

    public HealthController(IBroadcastSignalRMessage signalRBroadcaster, IHealthCheckService healthCheckService)
        : base(signalRBroadcaster)
    {
        _healthCheckService = healthCheckService;
    }

    [NonAction]
    public override Results<Ok<HealthResource>, NotFound> GetResourceByIdWithErrorHandler(int id)
    {
        return base.GetResourceByIdWithErrorHandler(id);
    }

    protected override HealthResource GetResourceById(int id)
    {
        throw new NotImplementedException();
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<HealthResource>> GetHealth()
    {
        return TypedResults.Ok(_healthCheckService.Results().ToResource());
    }

    [NonAction]
    public void Handle(HealthCheckCompleteEvent message)
    {
        BroadcastResourceChange(ModelAction.Sync);
    }
}
