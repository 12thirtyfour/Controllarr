using FluentValidation.Results;

namespace Controllarr.Core.Validation
{
    public class ControllarrValidationFailure : ValidationFailure
    {
        public bool IsWarning { get; set; }
        public string DetailedDescription { get; set; }
        public string InfoLink { get; set; }

        public ControllarrValidationFailure(string propertyName, string error)
            : base(propertyName, error)
        {
        }

        public ControllarrValidationFailure(string propertyName, string error, object attemptedValue)
            : base(propertyName, error, attemptedValue)
        {
        }

        public ControllarrValidationFailure(ValidationFailure validationFailure)
            : base(validationFailure.PropertyName, validationFailure.ErrorMessage, validationFailure.AttemptedValue)
        {
            CustomState = validationFailure.CustomState;
            var state = validationFailure.CustomState as ControllarrValidationState;

            IsWarning = state is { IsWarning: true };
        }
    }
}
