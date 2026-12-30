using Controllarr.Core.Configuration;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.Settings;

public class UiSettingsResource : RestResource
{
    // UI
    public int FirstDayOfWeek { get; set; }

    // Dates
    public string? ShortDateFormat { get; set; }
    public string? LongDateFormat { get; set; }
    public string? TimeFormat { get; set; }
    public string? TimeZone { get; set; }
    public bool ShowRelativeDates { get; set; }

    public bool EnableColorImpairedMode { get; set; }
    public string? Theme { get; set; }
    public int UiLanguage { get; set; }
    public string? ConsoleRegion { get; set; }
    public bool MatchConsoleTheme { get; set; }
    public bool SetupWizardCompleted { get; set; }
}

public static class UiSettingsResourceMapper
{
    public static UiSettingsResource ToResource(IConfigFileProvider config, IConfigService model)
    {
        return new UiSettingsResource
        {
            FirstDayOfWeek = model.FirstDayOfWeek,

            ShortDateFormat = model.ShortDateFormat,
            LongDateFormat = model.LongDateFormat,
            TimeFormat = model.TimeFormat,
            TimeZone = model.TimeZone,
            ShowRelativeDates = model.ShowRelativeDates,

            EnableColorImpairedMode = model.EnableColorImpairedMode,
            Theme = config.Theme,
            UiLanguage = model.UILanguage,
            ConsoleRegion = model.ConsoleRegion,
            MatchConsoleTheme = model.MatchConsoleTheme,
            SetupWizardCompleted = model.SetupWizardCompleted
        };
    }
}
