using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using FluentValidation.Results;

namespace Controllarr.Core.Validation
{
    public class ControllarrValidationResult : ValidationResult
    {
        public ControllarrValidationResult()
        {
            Failures = new List<ControllarrValidationFailure>();
            Errors = new List<ControllarrValidationFailure>();
            Warnings = new List<ControllarrValidationFailure>();
        }

        public ControllarrValidationResult(ValidationResult validationResult)
            : this(validationResult.Errors)
        {
        }

        public ControllarrValidationResult(IEnumerable<ValidationFailure> failures)
        {
            var errors = new List<ControllarrValidationFailure>();
            var warnings = new List<ControllarrValidationFailure>();

            foreach (var failureBase in failures)
            {
                if (failureBase is not ControllarrValidationFailure failure)
                {
                    failure = new ControllarrValidationFailure(failureBase);
                }

                if (failure.IsWarning)
                {
                    warnings.Add(failure);
                }
                else
                {
                    errors.Add(failure);
                }
            }

            Failures = errors.Concat(warnings).ToList();
            Errors = errors;
            errors.ForEach(base.Errors.Add);
            Warnings = warnings;
        }

        public IList<ControllarrValidationFailure> Failures { get; private set; }
        public new IList<ControllarrValidationFailure> Errors { get; private set; }
        public IList<ControllarrValidationFailure> Warnings { get; private set; }

        public virtual bool HasWarnings => Warnings.Any();

        public override bool IsValid => Errors.Empty();
    }
}
