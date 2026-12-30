using System;
using Controllarr.Core.Platforms;
using FluentValidation.Validators;

namespace Controllarr.Core.Validation.Paths
{
    public class PlatformExistsValidator : PropertyValidator
    {
        private readonly IPlatformService _seriesService;

        public PlatformExistsValidator(IPlatformService seriesService)
        {
            _seriesService = seriesService;
        }

        protected override string GetDefaultMessageTemplate() => "This platform has already been added";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            var catalogId = Convert.ToInt32(context.PropertyValue.ToString());

            return !_seriesService.AllPlatformCatalogIds().ContainsValue(catalogId);
        }
    }

    public class SeriesExistsValidator : PlatformExistsValidator
    {
        public SeriesExistsValidator(IPlatformService seriesService)
            : base(seriesService)
        {
        }
    }
}
