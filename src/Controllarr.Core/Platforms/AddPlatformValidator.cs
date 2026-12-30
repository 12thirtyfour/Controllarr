using Controllarr.Core.Validation.Paths;
using FluentValidation;
using FluentValidation.Results;

namespace Controllarr.Core.Platforms
{
    public interface IAddPlatformValidator
    {
        ValidationResult Validate(Platform instance);
    }

    public class AddPlatformValidator : AbstractValidator<Platform>, IAddPlatformValidator
    {
        public AddPlatformValidator(RootFolderValidator rootFolderValidator,
                                  SeriesPathValidator seriesPathValidator,
                                  SeriesAncestorValidator seriesAncestorValidator,
                                  SeriesTitleSlugValidator seriesTitleSlugValidator)
        {
            RuleFor(c => c.Path).Cascade(CascadeMode.Stop)
                .IsValidPath()
                                .SetValidator(rootFolderValidator)
                                .SetValidator(seriesPathValidator)
                                .SetValidator(seriesAncestorValidator);

            RuleFor(c => c.TitleSlug).SetValidator(seriesTitleSlugValidator);
        }
    }
}
