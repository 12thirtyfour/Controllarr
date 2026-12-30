using System.Collections.Generic;
using System.Text.Json;
using Controllarr.Common.Extensions;
using Controllarr.Core.Annotations;
using Controllarr.Core.Validation;
using FluentValidation;

namespace Controllarr.Core.Download.Clients.UTorrent
{
    public class UTorrentSettingsValidator : AbstractValidator<UTorrentSettings>
    {
        public UTorrentSettingsValidator()
        {
            RuleFor(c => c.Host).ValidHost();
            RuleFor(c => c.Port).InclusiveBetween(1, 65535);
            RuleFor(c => c.UrlBase).ValidUrlBase().When(c => c.UrlBase.IsNotNullOrWhiteSpace());
            RuleFor(c => c.RomCategory).NotEmpty();
        }
    }

    public class UTorrentSettings : DownloadClientSettingsBase<UTorrentSettings>
    {
        private static readonly UTorrentSettingsValidator Validator = new();

        public UTorrentSettings()
        {
            Host = "localhost";
            Port = 8080;
            RomCategory = "roms";
        }

        [FieldDefinition(0, Label = "Host", Type = FieldType.Textbox)]
        public string Host { get; set; }

        [FieldDefinition(1, Label = "Port", Type = FieldType.Textbox)]
        public int Port { get; set; }

        [FieldDefinition(2, Label = "UseSsl", Type = FieldType.Checkbox, HelpText = "DownloadClientSettingsUseSslHelpText")]
        [FieldToken(TokenField.HelpText, "UseSsl", "clientName", "uTorrent")]
        public bool UseSsl { get; set; }

        [FieldDefinition(3, Label = "UrlBase", Type = FieldType.Textbox, Advanced = true, HelpText = "DownloadClientSettingsUrlBaseHelpText")]
        [FieldToken(TokenField.HelpText, "UrlBase", "clientName", "uTorrent")]
        [FieldToken(TokenField.HelpText, "UrlBase", "url", "http://[host]:[port]/[urlBase]/api")]
        public string UrlBase { get; set; }

        [FieldDefinition(4, Label = "Username", Type = FieldType.Textbox, Privacy = PrivacyLevel.UserName)]
        public string Username { get; set; }

        [FieldDefinition(5, Label = "Password", Type = FieldType.Password, Privacy = PrivacyLevel.Password)]
        public string Password { get; set; }

        [FieldDefinition(6, Label = "Category", Type = FieldType.Textbox, HelpText = "DownloadClientSettingsCategoryHelpText")]
        public string RomCategory { get; set; }

        [FieldDefinition(7, Label = "PostImportCategory", Type = FieldType.Textbox, Advanced = true, HelpText = "DownloadClientSettingsPostImportCategoryHelpText")]
        public string RomImportedCategory { get; set; }

        [FieldDefinition(8, Label = "DownloadClientSettingsRecentPriority", Type = FieldType.Select, SelectOptions = typeof(UTorrentPriority), HelpText = "DownloadClientSettingsRecentPriorityEpisodeHelpText")]
        public int RecentRomPriority { get; set; }

        [FieldDefinition(9, Label = "DownloadClientSettingsOlderPriority", Type = FieldType.Select, SelectOptions = typeof(UTorrentPriority), HelpText = "DownloadClientSettingsOlderPriorityEpisodeHelpText")]
        public int OlderRomPriority { get; set; }

        [FieldDefinition(10, Label = "DownloadClientSettingsInitialState", Type = FieldType.Select, SelectOptions = typeof(UTorrentState), HelpText = "DownloadClientSettingsInitialStateHelpText")]
        [FieldToken(TokenField.HelpText, "DownloadClientSettingsInitialState", "clientName", "uTorrent")]
        public int IntialState { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }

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

            if (TryGetLegacyInt32(legacyData, "recentTvPriority", out var recentTvPriority))
            {
                RecentRomPriority = recentTvPriority;
            }

            if (TryGetLegacyInt32(legacyData, "olderTvPriority", out var olderTvPriority))
            {
                OlderRomPriority = olderTvPriority;
            }
        }
    }
}
