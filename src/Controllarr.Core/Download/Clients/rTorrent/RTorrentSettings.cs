using System.Collections.Generic;
using System.Text.Json;
using Controllarr.Core.Annotations;
using Controllarr.Core.Validation;
using FluentValidation;

namespace Controllarr.Core.Download.Clients.RTorrent
{
    public class RTorrentSettingsValidator : AbstractValidator<RTorrentSettings>
    {
        public RTorrentSettingsValidator()
        {
            RuleFor(c => c.Host).ValidHost();
            RuleFor(c => c.Port).InclusiveBetween(1, 65535);
            RuleFor(c => c.RomCategory).NotEmpty()
                                       .WithMessage("A category is recommended")
                                       .AsWarning();
        }
    }

    public class RTorrentSettings : DownloadClientSettingsBase<RTorrentSettings>
    {
        private static readonly RTorrentSettingsValidator Validator = new();

        public RTorrentSettings()
        {
            Host = "localhost";
            Port = 8080;
            UrlBase = "RPC2";
            RomCategory = "roms";
            OlderRomPriority = (int)RTorrentPriority.Normal;
            RecentRomPriority = (int)RTorrentPriority.Normal;
        }

        [FieldDefinition(0, Label = "Host", Type = FieldType.Textbox)]
        public string Host { get; set; }

        [FieldDefinition(1, Label = "Port", Type = FieldType.Textbox)]
        public int Port { get; set; }

        [FieldDefinition(2, Label = "UseSsl", Type = FieldType.Checkbox, HelpText = "DownloadClientSettingsUseSslHelpText")]
        [FieldToken(TokenField.HelpText, "UseSsl", "clientName", "rTorrent")]
        public bool UseSsl { get; set; }

        [FieldDefinition(3, Label = "DownloadClientRTorrentSettingsUrlPath", Type = FieldType.Textbox, HelpText = "DownloadClientRTorrentSettingsUrlPathHelpText")]
        [FieldToken(TokenField.HelpText, "DownloadClientRTorrentSettingsUrlPath", "url", "http(s)://[host]:[port]/[urlPath]")]
        [FieldToken(TokenField.HelpText, "DownloadClientRTorrentSettingsUrlPath", "url2", "/plugins/rpc/rpc.php")]
        public string UrlBase { get; set; }

        [FieldDefinition(4, Label = "Username", Type = FieldType.Textbox, Privacy = PrivacyLevel.UserName)]
        public string Username { get; set; }

        [FieldDefinition(5, Label = "Password", Type = FieldType.Password, Privacy = PrivacyLevel.Password)]
        public string Password { get; set; }

        [FieldDefinition(6, Label = "Category", Type = FieldType.Textbox, HelpText = "DownloadClientSettingsCategoryHelpText")]
        public string RomCategory { get; set; }

        [FieldDefinition(7, Label = "PostImportCategory", Type = FieldType.Textbox, Advanced = true, HelpText = "DownloadClientSettingsPostImportCategoryHelpText")]
        public string RomImportedCategory { get; set; }

        [FieldDefinition(8, Label = "Directory", Type = FieldType.Textbox, Advanced = true, HelpText = "DownloadClientRTorrentSettingsDirectoryHelpText")]
        public string RomDirectory { get; set; }

        [FieldDefinition(9, Label = "DownloadClientSettingsRecentPriority", Type = FieldType.Select, SelectOptions = typeof(RTorrentPriority), HelpText = "DownloadClientSettingsRecentPriorityEpisodeHelpText")]
        public int RecentRomPriority { get; set; }

        [FieldDefinition(10, Label = "DownloadClientSettingsOlderPriority", Type = FieldType.Select, SelectOptions = typeof(RTorrentPriority), HelpText = "DownloadClientSettingsOlderPriorityEpisodeHelpText")]
        public int OlderRomPriority { get; set; }

        [FieldDefinition(11, Label = "DownloadClientRTorrentSettingsAddStopped", Type = FieldType.Checkbox, HelpText = "DownloadClientRTorrentSettingsAddStoppedHelpText")]
        public bool AddStopped { get; set; }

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
