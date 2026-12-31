using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using FluentValidation.Validators;

namespace Controllarr.Api.V5.Platforms;

public class PlatformRegionTypeValidator : PropertyValidator
{
    private readonly ISeriesRepository _seriesRepository;
    private readonly IMediaFileService _mediaFileService;

    public PlatformRegionTypeValidator(ISeriesRepository seriesRepository, IMediaFileService mediaFileService)
    {
        _seriesRepository = seriesRepository;
        _mediaFileService = mediaFileService;
    }

    protected override string GetDefaultMessageTemplate() => "Unable to change Region Type for a platform with ROM files";

    protected override bool IsValid(PropertyValidatorContext context)
    {
        if (context.PropertyValue is not string seasonType)
        {
            return true;
        }

        if (context.InstanceToValidate is not PlatformResource seriesResource || seriesResource.Id == 0)
        {
            return true;
        }

        var series = _seriesRepository.Find(seriesResource.Id);

        if (series == null || series.SeasonType == seasonType)
        {
            return true;
        }

        return _mediaFileService.GetFilesBySeries(series.Id).Count == 0;
    }
}

public class PlatformSeasonTypeValidator : PlatformRegionTypeValidator
{
    public PlatformSeasonTypeValidator(ISeriesRepository seriesRepository, IMediaFileService mediaFileService)
        : base(seriesRepository, mediaFileService)
    {
    }
}

public class SeriesSeasonTypeValidator : PlatformRegionTypeValidator
{
    public SeriesSeasonTypeValidator(ISeriesRepository seriesRepository, IMediaFileService mediaFileService)
        : base(seriesRepository, mediaFileService)
    {
    }
}
