using Controllarr.Core.Validation;

namespace Controllarr.Core.ThingiProvider
{
    public class NullConfig : IProviderConfig
    {
        public static readonly NullConfig Instance = new NullConfig();

        public ControllarrValidationResult Validate()
        {
            return new ControllarrValidationResult();
        }
    }
}
