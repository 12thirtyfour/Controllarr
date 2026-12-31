using System.IO;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MetadataSource.Game
{
    [TestFixture]
    public class PlatformRegistryFixture
    {
        [Test]
        public void should_load_all_platforms_with_metadata_and_extensions()
        {
            var registry = new PlatformRegistry();
            var all = registry.GetAll();

            all.Should().HaveCountGreaterThanOrEqualTo(95);
            all.Should().OnlyContain(p =>
                !string.IsNullOrWhiteSpace(p.Slug) &&
                !string.IsNullOrWhiteSpace(p.Name) &&
                p.CatalogId > 0 &&
                p.Extensions != null &&
                p.Extensions.Count > 0);
        }

        [Test]
        public void should_resolve_hardware_preset_mappings_and_device_support()
        {
            var registry = new PlatformRegistry();

            registry.GetMisterCore("snes").Should().Be("SNES");
            registry.GetMisterRelativePath("fds").Should().Be(Path.Combine("NES", "FDS"));
            registry.GetAnaloguePocketCore("tg16").Should().Be("pce");
            registry.GetAnaloguePocketRelativePath("snes").Should().Be(Path.Combine("Assets", "snes", "common", "SNES"));
            registry.GetOnionOsCode("nes").Should().Be("FC");
            registry.GetEmulationStationSlug("genesis").Should().Be("megadrive");
            registry.GetRetroArchSystem("nes").Should().Be("Nintendo - Nintendo Entertainment System");

            registry.IsDeviceSupported("mister", "snes").Should().BeTrue();
            registry.IsDeviceSupported("analogue_pocket", "ps1").Should().BeFalse();
            registry.IsDeviceSupported("everdrive", "ps1").Should().BeFalse();
            registry.IsDeviceSupported("everdrive_virtual", "ps1").Should().BeTrue();
            registry.IsDeviceSupported("mister", "sgb").Should().BeTrue();
        }

        [Test]
        public void should_expose_media_capabilities_and_normalize_aliases()
        {
            var registry = new PlatformRegistry();

            registry.IsOpticalRedump("ps1").Should().BeTrue();
            registry.IsOpticalRedump("snes").Should().BeFalse();
            registry.SupportsChd("dreamcast").Should().BeTrue();
            registry.SupportsChd("gamecube").Should().BeFalse();
            registry.SupportsRvz("gamecube").Should().BeTrue();
            registry.SupportsRvz("wii").Should().BeTrue();
            registry.SupportsRvz("ps1").Should().BeFalse();

            registry.FindBySlugOrAlias("Super Famicom")?.Slug.Should().Be("snes");
            PlatformCompatibilityValidator.NormalizePlatformSlug("Super Famicom", "Super Famicom").Should().Be("snes");
            PlatformCompatibilityValidator.NormalizePlatformSlug("gamegear", "Game Gear").Should().Be("gg");
        }
    }
}
