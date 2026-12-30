using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Controllarr.Core.MetadataSource.Game
{
    public class PlatformRegistry : IPlatformRegistry
    {
        private static readonly Dictionary<string, string> SlugAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["gamegear"] = "gg",
            ["sega32x"] = "32x",
            ["wonderswancolor"] = "wonderswan",
            ["ds"] = "nds",
            ["dsi"] = "nds",
            ["pokemini"] = "pokemonmini",
            ["virtualboy"] = "vb"
        };

        private static readonly HashSet<string> SgbSupportedDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mister",
            "everdrive",
            "everdrive_virtual",
            "onionos",
            "garlicos",
            "arkos",
            "fxpakpro"
        };

        internal static PlatformRegistry Default { get; } = new PlatformRegistry();

        private readonly IReadOnlyList<PlatformCatalogEntry> _platforms;
        private readonly Dictionary<string, PlatformCatalogEntry> _bySlug;
        private readonly Dictionary<int, PlatformCatalogEntry> _byCatalogId;
        private readonly Dictionary<string, PlatformCatalogEntry> _byAlias;
        private readonly Dictionary<string, HashSet<string>> _deviceSupportIndex;

        public PlatformRegistry()
        {
            _platforms = LoadPlatformsFromEmbeddedResource();
            _bySlug = new Dictionary<string, PlatformCatalogEntry>(StringComparer.OrdinalIgnoreCase);
            _byCatalogId = new Dictionary<int, PlatformCatalogEntry>();
            _byAlias = new Dictionary<string, PlatformCatalogEntry>(StringComparer.OrdinalIgnoreCase);
            _deviceSupportIndex = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in _platforms)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Slug))
                {
                    continue;
                }

                _bySlug[entry.Slug] = entry;
                if (entry.CatalogId > 0)
                {
                    _byCatalogId[entry.CatalogId] = entry;
                }

                RegisterAlias(_byAlias, entry.Slug, entry);
                RegisterAlias(_byAlias, entry.Name, entry);
                RegisterAlias(_byAlias, entry.ShortName, entry);

                if (entry.Aliases != null)
                {
                    foreach (var alias in entry.Aliases)
                    {
                        RegisterAlias(_byAlias, alias, entry);
                    }
                }

                if (entry.Hardware?.SupportedDevices != null)
                {
                    foreach (var device in entry.Hardware.SupportedDevices)
                    {
                        if (string.IsNullOrWhiteSpace(device))
                        {
                            continue;
                        }

                        if (!_deviceSupportIndex.TryGetValue(device, out var slugSet))
                        {
                            slugSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            _deviceSupportIndex[device] = slugSet;
                        }

                        slugSet.Add(entry.Slug);
                    }
                }
            }
        }

        public IReadOnlyList<PlatformCatalogEntry> GetAll()
        {
            return _platforms;
        }

        public PlatformCatalogEntry FindBySlug(string slug)
        {
            if (string.IsNullOrWhiteSpace(slug))
            {
                return null;
            }

            var canonical = CanonicalizeSlug(slug);
            return _bySlug.TryGetValue(canonical, out var entry) ? entry : null;
        }

        public PlatformCatalogEntry FindByCatalogId(int catalogId)
        {
            if (catalogId <= 0)
            {
                return null;
            }

            return _byCatalogId.TryGetValue(catalogId, out var entry) ? entry : null;
        }

        public PlatformCatalogEntry FindBySlugOrAlias(string slugOrAlias)
        {
            if (string.IsNullOrWhiteSpace(slugOrAlias))
            {
                return null;
            }

            var trimmed = slugOrAlias.Trim();
            var canonical = CanonicalizeSlug(trimmed);
            if (_bySlug.TryGetValue(canonical, out var bySlug))
            {
                return bySlug;
            }

            return _byAlias.TryGetValue(trimmed, out var byAlias) ? byAlias : null;
        }

        public bool IsDeviceSupported(string deviceKey, string canonicalSlug)
        {
            if (string.IsNullOrWhiteSpace(deviceKey) || string.IsNullOrWhiteSpace(canonicalSlug))
            {
                return false;
            }

            var norm = CanonicalizeSlug(canonicalSlug);
            if (string.Equals(norm, "sgb", StringComparison.OrdinalIgnoreCase))
            {
                return SgbSupportedDevices.Contains(deviceKey.Trim());
            }

            return _deviceSupportIndex.TryGetValue(deviceKey.Trim(), out var slugs) && slugs.Contains(norm);
        }

        public string GetMisterCore(string slug, string fallback = null)
        {
            var norm = CanonicalizeSlug(slug);
            if (string.Equals(norm, "sgb", StringComparison.OrdinalIgnoreCase))
            {
                return "SGB";
            }

            var core = FindBySlug(norm)?.Hardware?.MisterCore;
            return !string.IsNullOrWhiteSpace(core) ? core : fallback;
        }

        public string GetMisterRelativePath(string slug, string fallback = null)
        {
            var norm = CanonicalizeSlug(slug);
            if (string.Equals(norm, "sgb", StringComparison.OrdinalIgnoreCase))
            {
                return "SGB";
            }

            var rel = FindBySlug(norm)?.Hardware?.MisterRelativePath;
            if (!string.IsNullOrWhiteSpace(rel))
            {
                return CombineForwardSlashPath(rel);
            }

            return GetMisterCore(norm, fallback);
        }

        public string GetAnaloguePocketCore(string slug, string fallback = null)
        {
            var core = FindBySlug(slug)?.Hardware?.AnaloguePocketCore;
            return !string.IsNullOrWhiteSpace(core) ? core : fallback;
        }

        public string GetAnaloguePocketRelativePath(string slug, string fallback = null)
        {
            var rel = FindBySlug(slug)?.Hardware?.AnaloguePocketRelativePath;
            if (!string.IsNullOrWhiteSpace(rel))
            {
                return CombineForwardSlashPath(rel);
            }

            var core = GetAnaloguePocketCore(slug, fallback);
            return !string.IsNullOrWhiteSpace(core)
                ? Path.Combine("Assets", core, "common")
                : fallback;
        }

        public string GetOnionOsCode(string slug, string fallback = null)
        {
            var code = FindBySlug(slug)?.Hardware?.OnionOsCode;
            return !string.IsNullOrWhiteSpace(code) ? code : fallback;
        }

        public string GetEmulationStationSlug(string slug, string fallback = null)
        {
            var esSlug = FindBySlug(slug)?.Hardware?.EmulationStationSlug;
            return !string.IsNullOrWhiteSpace(esSlug) ? esSlug : fallback;
        }

        public string GetBatoceraSlug(string slug, string fallback = null)
        {
            var hw = FindBySlug(slug)?.Hardware;
            if (!string.IsNullOrWhiteSpace(hw?.BatoceraSlug))
            {
                return hw.BatoceraSlug;
            }

            return !string.IsNullOrWhiteSpace(hw?.EmulationStationSlug) ? hw.EmulationStationSlug : fallback;
        }

        public string GetEverdriveFolder(string slug, string fallback = null)
        {
            var hw = FindBySlug(slug)?.Hardware;
            if (!string.IsNullOrWhiteSpace(hw?.EverdriveFolder))
            {
                return hw.EverdriveFolder;
            }

            return GetMisterCore(slug, fallback);
        }

        public string GetRetroArchSystem(string slug, string fallback = null)
        {
            var entry = FindBySlug(slug);
            if (entry == null)
            {
                return fallback;
            }

            if (!string.IsNullOrWhiteSpace(entry.Hardware?.RetroArchSystem))
            {
                return entry.Hardware.RetroArchSystem;
            }

            return !string.IsNullOrWhiteSpace(entry.LibretroSystemName)
                ? entry.LibretroSystemName
                : fallback;
        }

        public bool IsOpticalRedump(string slug)
        {
            return FindBySlug(slug)?.Media?.IsOpticalRedump ?? false;
        }

        public bool SupportsChd(string slug)
        {
            return FindBySlug(slug)?.Media?.SupportsChd ?? false;
        }

        public bool SupportsRvz(string slug)
        {
            return FindBySlug(slug)?.Media?.SupportsRvz ?? false;
        }

        private static string CanonicalizeSlug(string slug)
        {
            if (string.IsNullOrWhiteSpace(slug))
            {
                return string.Empty;
            }

            var trimmed = slug.Trim();
            return SlugAliases.TryGetValue(trimmed, out var canonical) ? canonical : trimmed;
        }

        private static string CombineForwardSlashPath(string relativePath)
        {
            var parts = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? Path.Combine(parts) : relativePath;
        }

        private static void RegisterAlias(Dictionary<string, PlatformCatalogEntry> map, string key, PlatformCatalogEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(key) && !map.ContainsKey(key.Trim()))
            {
                map[key.Trim()] = entry;
            }
        }

        private static IReadOnlyList<PlatformCatalogEntry> LoadPlatformsFromEmbeddedResource()
        {
            var assembly = typeof(PlatformRegistry).Assembly;
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith(".platforms_catalog.json", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(resourceName))
            {
                throw new InvalidOperationException("Missing embedded platform catalog resource: platforms_catalog.json");
            }

            using var stream = assembly.GetManifestResourceStream(resourceName);
            using var reader = new StreamReader(stream);
            return JsonConvert.DeserializeObject<List<PlatformCatalogEntry>>(reader.ReadToEnd())
                ?? new List<PlatformCatalogEntry>();
        }
    }
}
