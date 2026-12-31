using Controllarr.Core.Validation;

namespace Controllarr.Core.ThingiProvider
{
    public interface IProviderConfig
    {
        ControllarrValidationResult Validate();
    }
}
