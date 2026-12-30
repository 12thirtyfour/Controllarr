using Controllarr.Common.Extensions;
using Controllarr.Core.Validation;
using Controllarr.Core.Validation.Paths;
using FluentValidation;

namespace Controllarr.Api.V3.Platforms
{
    public class PlatformEditorValidator : AbstractValidator<Controllarr.Core.Platforms.Platform>
    {
        public PlatformEditorValidator(RootFolderExistsValidator rootFolderExistsValidator, QualityProfileExistsValidator qualityProfileExistsValidator)
        {
            RuleFor(s => s.RootFolderPath).Cascade(CascadeMode.Stop)
                .IsValidPath()
                .SetValidator(rootFolderExistsValidator)
                .When(s => s.RootFolderPath.IsNotNullOrWhiteSpace());

            RuleFor(c => c.QualityProfileId).Cascade(CascadeMode.Stop)
                .ValidId()
                .SetValidator(qualityProfileExistsValidator);
        }
    }

    public class SeriesEditorValidator : PlatformEditorValidator
    {
        public SeriesEditorValidator(RootFolderExistsValidator rootFolderExistsValidator, QualityProfileExistsValidator qualityProfileExistsValidator)
            : base(rootFolderExistsValidator, qualityProfileExistsValidator)
        {
        }
    }
}
