using Controllarr.Http.REST;
using NzbDrone.Core.Configuration;

namespace Controllarr.Api.V3.Config
{
    public class UiConfigResource : RestResource
    {
        // Calendar
        public int FirstDayOfWeek { get; set; }
        public string CalendarWeekColumnHeader { get; set; }

        // Dates
        public string ShortDateFormat { get; set; }
        public string LongDateFormat { get; set; }
        public string TimeFormat { get; set; }
        public string TimeZone { get; set; }
        public bool ShowRelativeDates { get; set; }

        public bool EnableColorImpairedMode { get; set; }
        public string Theme { get; set; }
        public int UILanguage { get; set; }
        public string ConsoleRegion { get; set; }
        public bool SetupWizardCompleted { get; set; }
    }

    public static class UiConfigResourceMapper
    {
        public static UiConfigResource ToResource(IConfigFileProvider config, IConfigService model)
        {
            return new UiConfigResource
            {
                FirstDayOfWeek = model.FirstDayOfWeek,
                CalendarWeekColumnHeader = model.CalendarWeekColumnHeader,

                ShortDateFormat = model.ShortDateFormat,
                LongDateFormat = model.LongDateFormat,
                TimeFormat = model.TimeFormat,
                TimeZone = model.TimeZone,
                ShowRelativeDates = model.ShowRelativeDates,

                EnableColorImpairedMode = model.EnableColorImpairedMode,
                Theme = config.Theme,
                UILanguage = model.UILanguage,
                ConsoleRegion = model.ConsoleRegion ?? config.ConsoleRegion ?? "US",
                SetupWizardCompleted = model.SetupWizardCompleted
            };
        }
    }
}
