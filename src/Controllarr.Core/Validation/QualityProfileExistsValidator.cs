using Controllarr.Core.Profiles.Qualities;
using FluentValidation.Validators;

namespace Controllarr.Core.Validation
{
    public class QualityProfileExistsValidator : PropertyValidator
    {
        private readonly IQualityProfileService _qualityProfileService;

        public QualityProfileExistsValidator(IQualityProfileService qualityProfileService)
        {
            _qualityProfileService = qualityProfileService;
        }

        protected override string GetDefaultMessageTemplate() => "Quality Profile does not exist";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            // Quality profiles are obsolete in Controllarr. Validation always succeeds.
            return true;
        }
    }
}
