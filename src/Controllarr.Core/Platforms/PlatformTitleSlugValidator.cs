using System.Linq;
using Controllarr.Common.Extensions;
using FluentValidation.Validators;

namespace Controllarr.Core.Platforms
{
    public class PlatformTitleSlugValidator : PropertyValidator
    {
        private readonly IPlatformService _seriesService;

        public PlatformTitleSlugValidator(IPlatformService seriesService)
        {
            _seriesService = seriesService;
        }

        protected override string GetDefaultMessageTemplate() =>
            "Title slug '{slug}' is in use by platform '{seriesTitle}'. Check the FAQ for more information";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            dynamic instance = context.ParentContext.InstanceToValidate;
            var instanceId = (int)instance.Id;
            var slug = context.PropertyValue.ToString();

            var conflictingSeries = _seriesService.GetAllSeries()
                                                  .FirstOrDefault(s => s.TitleSlug.IsNotNullOrWhiteSpace() &&
                                                               s.TitleSlug.Equals(context.PropertyValue.ToString()) &&
                                                               s.Id != instanceId);

            if (conflictingSeries == null)
            {
                return true;
            }

            context.MessageFormatter.AppendArgument("slug", slug);
            context.MessageFormatter.AppendArgument("seriesTitle", conflictingSeries.Title);

            return false;
        }
    }

    public class SeriesTitleSlugValidator : PlatformTitleSlugValidator
    {
        public SeriesTitleSlugValidator(IPlatformService seriesService)
            : base(seriesService)
        {
        }
    }
}
