using Controllarr.Core.Localization;
using Controllarr.Http;
using Controllarr.Http.REST;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Localization;

[V5ApiController]
public class LocalizationController : RestController<LocalizationResource>
{
    private readonly ILocalizationService _localizationService;

    public LocalizationController(ILocalizationService localizationService)
    {
        _localizationService = localizationService;
    }

    protected override LocalizationResource GetResourceById(int id)
    {
        return _localizationService.GetLocalizationDictionary().ToResource();
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<LocalizationResource> GetLocalization()
    {
        return TypedResults.Ok(GetResourceById(1));
    }

    [HttpGet("language")]
    [Produces("application/json")]
    public Ok<LocalizationLanguageResource> GetLanguage()
    {
        var identifier = _localizationService.GetLanguageIdentifier();

        return TypedResults.Ok(new LocalizationLanguageResource
        {
            Identifier = identifier
        });
    }
}
