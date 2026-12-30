using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Controllarr.Core.Annotations;
using Controllarr.Core.Validation;
using FluentValidation;

namespace Controllarr.Core.Download.Clients.Transmission
{
    public class TransmissionSettingsValidator : AbstractValidator<TransmissionSettings>
    {
        public TransmissionSettingsValidator()
        {
            RuleFor(c => c.Host).ValidHost();
            RuleFor(c => c.Port).InclusiveBetween(1, 65535);

            RuleFor(c => c.UrlBase).ValidUrlBase();

            RuleFor(c => c.RomCategory).Matches(@"^\.?[-a-z]*$", RegexOptions.IgnoreCase).WithMessage("Allowed characters a-z and -");
        }
    }

    public class TransmissionSettings : DownloadClientSettingsBase<TransmissionSettings>
    {
        private static readonly TransmissionSettingsValidator Validator = new();

        // This constructor is used when creating a new instance, such as the user adding a new Transmission client.
        public TransmissionSettings()
        {
            Host = "localhost";
            Port = 9091;
            UrlBase = "/transmission/";
            RomCategory = "roms";
        }

        // TODO: Remove this in v5
        // This constructor is used when deserializing from JSON, it will set the
        // category to the deserialized value, defaulting to null.
        [JsonConstructor]
        public TransmissionSettings(string romCategory = null)
        {
            Host = "localhost";
            Port = 9091;
            UrlBase = "/transmission/";
            RomCategory = romCategory;
        }

        [FieldDefinition(0, Label = "Host", Type = FieldType.Textbox)]
        public string Host { get; set; }

        [FieldDefinition(1, Label = "Port", Type = FieldType.Textbox)]
        public int Port { get; set; }

        [FieldDefinition(2, Label = "UseSsl", Type = FieldType.Checkbox, HelpText = "DownloadClientSettingsUseSslHelpText")]
        [FieldToken(TokenField.HelpText, "UseSsl", "clientName", "Transmission")]
        public bool UseSsl { get; set; }

        [FieldDefinition(3, Label = "UrlBase", Type = FieldType.Textbox, Advanced = true, HelpText = "DownloadClientTransmissionSettingsUrlBaseHelpText")]
        [FieldToken(TokenField.HelpText, "UrlBase", "clientName", "Transmission")]
        [FieldToken(TokenField.HelpText, "UrlBase", "url", "http://[host]:[port]/[urlBase]/rpc")]
        [FieldToken(TokenField.HelpText, "UrlBase", "defaultUrl", "/transmission/")]
        public string UrlBase { get; set; }

        [FieldDefinition(4, Label = "Username", Type = FieldType.Textbox, Privacy = PrivacyLevel.UserName)]
        public string Username { get; set; }

        [FieldDefinition(5, Label = "Password", Type = FieldType.Password, Privacy = PrivacyLevel.Password)]
        public string Password { get; set; }

        [FieldDefinition(6, Label = "Category", Type = FieldType.Textbox, HelpText = "DownloadClientTransmissionSettingsCategoryHelpText")]
        public string RomCategory { get; set; }

        [FieldDefinition(7, Label = "PostImportCategory", Type = FieldType.Textbox, Advanced = true, HelpText = "DownloadClientSettingsPostImportCategoryHelpText")]
        public string RomImportedCategory { get; set; }

        [FieldDefinition(8, Label = "Directory", Type = FieldType.Textbox, Advanced = true, HelpText = "DownloadClientTransmissionSettingsDirectoryHelpText")]
        public string RomDirectory { get; set; }

        [FieldDefinition(9, Label = "DownloadClientSettingsRecentPriority", Type = FieldType.Select, SelectOptions = typeof(TransmissionPriority), HelpText = "DownloadClientSettingsRecentPriorityEpisodeHelpText")]
        public int RecentRomPriority { get; set; }

        [FieldDefinition(10, Label = "DownloadClientSettingsOlderPriority", Type = FieldType.Select, SelectOptions = typeof(TransmissionPriority), HelpText = "DownloadClientSettingsOlderPriorityEpisodeHelpText")]
        public int OlderRomPriority { get; set; }

        [FieldDefinition(11, Label = "DownloadClientSettingsAddPaused", Type = FieldType.Checkbox)]
        public bool AddPaused { get; set; }

        protected override void ApplyLegacyJsonData(IReadOnlyDictionary<string, JsonElement> legacyData)
        {
            if (TryGetLegacyString(legacyData, "tvCategory", out var tvCategory))
            {
                RomCategory = tvCategory;
            }

            if (TryGetLegacyString(legacyData, "tvImportedCategory", out var tvImportedCategory))
            {
                RomImportedCategory = tvImportedCategory;
            }

            if (TryGetLegacyString(legacyData, "tvDirectory", out var tvDirectory))
            {
                RomDirectory = tvDirectory;
            }

            if (TryGetLegacyInt32(legacyData, "recentTvPriority", out var recentTvPriority))
            {
                RecentRomPriority = recentTvPriority;
            }

            if (TryGetLegacyInt32(legacyData, "olderTvPriority", out var olderTvPriority))
            {
                OlderRomPriority = olderTvPriority;
            }
        }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
