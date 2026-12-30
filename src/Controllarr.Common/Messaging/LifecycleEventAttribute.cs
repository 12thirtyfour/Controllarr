using System;

namespace Controllarr.Common.Messaging
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class LifecycleEventAttribute : Attribute
    {
    }
}
