using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Games;
using Controllarr.Core.Localization;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Notifications.Slack.Payloads;
using Controllarr.Core.Platforms;
using Controllarr.Core.Validation;
using FluentValidation.Results;

namespace Controllarr.Core.Notifications.Slack
{
    public class Slack : NotificationBase<SlackSettings>
    {
        private const string ControllarrIconUrl = "https://raw.githubusercontent.com/12thirtyfour/Controllarr/main/Logo/256.png";

        private readonly ISlackProxy _proxy;
        private readonly ILocalizationService _localizationService;

        public Slack(ISlackProxy proxy, ILocalizationService localizationService)
        {
            _proxy = proxy;
            _localizationService = localizationService;
        }

        public override string Name => "Slack";
        public override string Link => "https://my.slack.com/services/new/incoming-webhook/";

        public override void OnGrab(GrabMessage message)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Fallback = message.Message,
                    Title = message.Series.Title,
                    Text = message.Message,
                    Color = "warning"
                }
            };
            var payload = CreatePayload($"Grabbed: {message.Message}", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnDownload(DownloadMessage message)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Fallback = message.Message,
                    Title = message.Series.Title,
                    Text = message.Message,
                    Color = "good"
                }
            };
            var payload = CreatePayload($"Imported: {message.Message}", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnImportComplete(ImportCompleteMessage message)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Fallback = message.Message,
                    Title = message.Series.Title,
                    Text = message.Message,
                    Color = "good"
                }
            };
            var payload = CreatePayload($"Imported all expected ROMs: {message.Message}", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnRename(Platform series, List<RenamedRomFile> renamedFiles)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = series.Title,
                }
            };

            var payload = CreatePayload("Renamed", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnEpisodeFileDelete(GameDeleteMessage deleteMessage)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = GetTitle(deleteMessage.Series, deleteMessage.EpisodeFile.Games),
                }
            };

            var payload = CreatePayload(GAME_DELETED_TITLE, attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnSeriesAdd(PlatformAddMessage message)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = message.Series.Title,
                }
            };

            var payload = CreatePayload(PLATFORM_ADDED_TITLE, attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnSeriesDelete(PlatformDeleteMessage deleteMessage)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = deleteMessage.Series.Title,
                    Text = deleteMessage.DeletedFilesMessage
                }
            };

            var payload = CreatePayload(PLATFORM_DELETED_TITLE, attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnHealthIssue(HealthCheck.HealthCheck healthCheck)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = healthCheck.Source.Name,
                    Text = healthCheck.Message,
                    Color = healthCheck.Type == HealthCheck.HealthCheckResult.Warning ? "warning" : "danger"
                }
            };

            var payload = CreatePayload("Health Issue", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnHealthRestored(HealthCheck.HealthCheck previousCheck)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = previousCheck.Source.Name,
                    Text = $"The following issue is now resolved: {previousCheck.Message}",
                    Color = "good"
                }
            };

            var payload = CreatePayload("Health Issue Resolved", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnApplicationUpdate(ApplicationUpdateMessage updateMessage)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = Environment.MachineName,
                    Text = updateMessage.Message,
                    Color = "good"
                }
            };

            var payload = CreatePayload("Application Updated", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override void OnManualInteractionRequired(ManualInteractionRequiredMessage message)
        {
            var attachments = new List<Attachment>
            {
                new()
                {
                    Title = Environment.MachineName,
                    Text = message.Message,
                    Color = "warning"
                }
            };

            var payload = CreatePayload("Manual Interaction Required", attachments);

            _proxy.SendPayload(payload, Settings);
        }

        public override ValidationResult Test()
        {
            var failures = new List<ValidationFailure>();

            failures.AddIfNotNull(TestMessage());

            return new ValidationResult(failures);
        }

        public ValidationFailure TestMessage()
        {
            try
            {
                var message = $"Test message from Controllarr posted at {DateTime.Now}";
                var payload = CreatePayload(message);

                _proxy.SendPayload(payload, Settings);
            }
            catch (SlackExeption ex)
            {
                return new NzbDroneValidationFailure("Unable to post", _localizationService.GetLocalizedString("NotificationsValidationUnableToSendTestMessage", new Dictionary<string, object> { { "exceptionMessage", ex.Message } }));
            }

            return null;
        }

        private SlackPayload CreatePayload(string message, List<Attachment> attachments = null)
        {
            var icon = Settings.Icon;
            var channel = Settings.Channel;

            var payload = new SlackPayload
            {
                Username = Settings.Username,
                Text = message,
                Attachments = attachments
            };

            if (icon.IsNotNullOrWhiteSpace())
            {
                // Set the correct icon based on the value
                if (icon.StartsWith(":") && icon.EndsWith(":"))
                {
                    payload.IconEmoji = icon;
                }
                else
                {
                    payload.IconUrl = icon;
                }
            }
            else
            {
                payload.IconUrl = ControllarrIconUrl;
            }

            if (channel.IsNotNullOrWhiteSpace())
            {
                payload.Channel = channel;
            }

            return payload;
        }

        private string GetTitle(Platform series, List<Game> episodes)
        {
            if (series == null)
            {
                return null;
            }

            if (episodes == null || episodes.Empty())
            {
                return series.Title;
            }

            var regionName = RegionHelper.GetRegionName(episodes.First().RegionNumber);
            var gameTitles = string.Join(" + ", episodes.Select(e => e.Title).Where(t => t.IsNotNullOrWhiteSpace()));

            if (gameTitles.IsNullOrWhiteSpace())
            {
                return $"{series.Title} ({regionName})";
            }

            return $"{series.Title} ({regionName}) - {gameTitles}";
        }
    }
}
