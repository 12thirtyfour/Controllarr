using Controllarr.Core.Configuration;
using Controllarr.Http;
using Controllarr.Http.Validation;
using FluentValidation;

namespace Controllarr.Api.V5.Settings
{
    [V5ApiController("settings/indexer")]
    public class IndexerSettingsController : SettingsController<IndexerSettingsResource>
    {
        public IndexerSettingsController(IConfigFileProvider configFileProvider,
            IConfigService configService)
            : base(configFileProvider, configService)
        {
            SharedValidator.RuleFor(c => c.MinimumAge)
                           .GreaterThanOrEqualTo(0);

            SharedValidator.RuleFor(c => c.Retention)
                           .GreaterThanOrEqualTo(0);

            SharedValidator.RuleFor(c => c.RssSyncInterval)
                           .IsValidRssSyncInterval();
        }

        protected override IndexerSettingsResource ToResource(IConfigFileProvider configFile, IConfigService model)
        {
            return IndexerConfigResourceMapper.ToResource(model);
        }
    }
}
