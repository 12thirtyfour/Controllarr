using System;
using System.Collections.Generic;
using Equ;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Indexers.Lexaloffle
{
    public class LexaloffleIndexerSettingsValidator : AbstractValidator<LexaloffleIndexerSettings>
    {
        public LexaloffleIndexerSettingsValidator()
        {
            RuleFor(c => c.BaseUrl).ValidRootUrl();
        }
    }

    public class LexaloffleIndexerSettings : PropertywiseEquatable<LexaloffleIndexerSettings>, IIndexerSettings
    {
        private static readonly LexaloffleIndexerSettingsValidator Validator = new();

        public LexaloffleIndexerSettings()
        {
            BaseUrl = "https://www.lexaloffle.com";
            MultiLanguages = Array.Empty<int>();
            FailDownloads = new[]
            {
                (int)Indexers.FailDownloads.Executables,
                (int)Indexers.FailDownloads.PotentiallyDangerous,
                (int)Indexers.FailDownloads.UserDefinedExtensions
            };
        }

        [FieldDefinition(0, Label = "Lexaloffle Base URL", HelpText = "Base URL for Lexaloffle BBS (default: https://www.lexaloffle.com)")]
        public string BaseUrl { get; set; }

        [FieldDefinition(1, Type = FieldType.Select, SelectOptions = typeof(RealLanguageFieldConverter), Label = "IndexerSettingsMultiLanguage", HelpText = "IndexerSettingsMultiLanguageHelpText", Advanced = true)]
        public IEnumerable<int> MultiLanguages { get; set; }

        [FieldDefinition(2, Type = FieldType.Select, SelectOptions = typeof(FailDownloads), Label = "IndexerSettingsFailDownloads", HelpText = "IndexerSettingsFailDownloadsHelpText", Advanced = true)]
        public IEnumerable<int> FailDownloads { get; set; }

        public NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
