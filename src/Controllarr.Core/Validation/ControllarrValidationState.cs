namespace Controllarr.Core.Validation
{
    public class ControllarrValidationState
    {
        public static ControllarrValidationState Warning = new ControllarrValidationState { IsWarning = true };

        public bool IsWarning { get; set; }
    }
}
