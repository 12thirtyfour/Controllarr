using Microsoft.AspNetCore.Authorization.Infrastructure;

namespace Controllarr.Http.Authentication
{
    public class BypassableDenyAnonymousAuthorizationRequirement : DenyAnonymousAuthorizationRequirement
    {
    }
}
