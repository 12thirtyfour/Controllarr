using System;
using Controllarr.Common.Exceptions;

namespace Controllarr.Core.Datastore
{
    public class ModelNotFoundException : ControllarrException
    {
        public ModelNotFoundException(Type modelType, int modelId)
            : base("{0} with ID {1} does not exist", modelType.Name, modelId)
        {
        }
    }
}
