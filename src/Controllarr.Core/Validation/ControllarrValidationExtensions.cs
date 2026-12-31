using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;

namespace Controllarr.Core.Validation
{
    public static class ControllarrValidationExtensions
    {
        public static ControllarrValidationResult Filter(this ControllarrValidationResult result, params string[] fields)
        {
            var failures = result.Failures.Where(v => fields.Contains(v.PropertyName)).ToArray();

            return new ControllarrValidationResult(failures);
        }

        public static void ThrowOnError(this ControllarrValidationResult result)
        {
            if (!result.IsValid)
            {
                throw new ValidationException(result.Errors);
            }
        }

        public static bool HasErrors(this List<ValidationFailure> list)
        {
            return list.Any(item => item is not ControllarrValidationFailure { IsWarning: true });
        }
    }
}
