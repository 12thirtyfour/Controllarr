using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Platforms;
using FluentValidation.Validators;

namespace Controllarr.Core.Validation.Paths
{
    public class PlatformPathValidator : PropertyValidator
    {
        private readonly IPlatformService _seriesService;

        public PlatformPathValidator(IPlatformService seriesService)
        {
            _seriesService = seriesService;
        }

        protected override string GetDefaultMessageTemplate() => "Path '{path}' is already configured for another platform";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            context.MessageFormatter.AppendArgument("path", context.PropertyValue.ToString());

            dynamic instance = context.ParentContext.InstanceToValidate;
            var instanceId = (int)instance.Id;

            // Skip the path for this platform and any invalid paths
            return !_seriesService.GetAllSeriesPaths().Any(s => s.Key != instanceId &&
                                                                s.Value.IsPathValid(PathValidationType.CurrentOs) &&
                                                                s.Value.PathEquals(context.PropertyValue.ToString()));
        }
    }

    public class SeriesPathValidator : PlatformPathValidator
    {
        public SeriesPathValidator(IPlatformService seriesService)
            : base(seriesService)
        {
        }
    }
}
