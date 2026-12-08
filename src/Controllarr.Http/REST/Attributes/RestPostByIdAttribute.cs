using System;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Http.REST.Attributes
{
    [AttributeUsage(AttributeTargets.Method)]
    public class RestPostByIdAttribute : HttpPostAttribute
    {
    }
}
