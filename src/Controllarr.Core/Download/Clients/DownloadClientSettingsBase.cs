using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Controllarr.Core.ThingiProvider;
using Controllarr.Core.Validation;
using Equ;

namespace Controllarr.Core.Download.Clients
{
    public abstract class DownloadClientSettingsBase<TSettings> : IProviderConfig, IEquatable<TSettings>, IJsonOnDeserialized
        where TSettings : DownloadClientSettingsBase<TSettings>
    {
        private static readonly MemberwiseEqualityComparer<TSettings> Comparer = MemberwiseEqualityComparer<TSettings>.ByProperties;

        [JsonExtensionData]
        [JsonInclude]
        [MemberwiseEqualityIgnore]
        private Dictionary<string, JsonElement> LegacyJsonData { get; set; }

        public abstract ControllarrValidationResult Validate();

        void IJsonOnDeserialized.OnDeserialized()
        {
            if (LegacyJsonData == null || LegacyJsonData.Count == 0)
            {
                return;
            }

            ApplyLegacyJsonData(LegacyJsonData);
            LegacyJsonData = null;
        }

        protected virtual void ApplyLegacyJsonData(IReadOnlyDictionary<string, JsonElement> legacyData)
        {
        }

        protected static bool TryGetLegacyString(IReadOnlyDictionary<string, JsonElement> legacyData, string key, out string value)
        {
            if (TryGetLegacyElement(legacyData, key, out var element))
            {
                if (element.ValueKind == JsonValueKind.Null)
                {
                    value = null;
                    return true;
                }

                if (element.ValueKind == JsonValueKind.String)
                {
                    value = element.GetString();
                    return true;
                }
            }

            value = null;
            return false;
        }

        protected static bool TryGetLegacyInt32(IReadOnlyDictionary<string, JsonElement> legacyData, string key, out int value)
        {
            if (TryGetLegacyElement(legacyData, key, out var element) &&
                element.ValueKind == JsonValueKind.Number &&
                element.TryGetInt32(out value))
            {
                return true;
            }

            value = 0;
            return false;
        }

        private static bool TryGetLegacyElement(IReadOnlyDictionary<string, JsonElement> legacyData, string key, out JsonElement element)
        {
            if (legacyData.TryGetValue(key, out element))
            {
                return true;
            }

            foreach (var pair in legacyData)
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    element = pair.Value;
                    return true;
                }
            }

            element = default;
            return false;
        }

        public bool Equals(TSettings other)
        {
            return Comparer.Equals(this as TSettings, other);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as TSettings);
        }

        public override int GetHashCode()
        {
            return Comparer.GetHashCode(this as TSettings);
        }
    }
}
