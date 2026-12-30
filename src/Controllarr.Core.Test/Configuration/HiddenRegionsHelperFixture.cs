using Controllarr.Core.Configuration;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Configuration
{
    [TestFixture]
    public class HiddenRegionsHelperFixture
    {
        [Test]
        public void should_return_empty_set_for_null_or_whitespace()
        {
            HiddenRegionsHelper.ParseHiddenRegions(null).Should().BeEmpty();
            HiddenRegionsHelper.ParseHiddenRegions(string.Empty).Should().BeEmpty();
            HiddenRegionsHelper.ParseHiddenRegions("   ").Should().BeEmpty();
            HiddenRegionsHelper.NormalizeHiddenRegionsString("  ").Should().BeEmpty();
        }

        [Test]
        public void should_treat_frontend_and_backend_bios_ids_as_equivalent()
        {
            var fromFrontend = HiddenRegionsHelper.ParseHiddenRegions("-1");
            fromFrontend.Should().Contain(HiddenRegionsHelper.FrontendBiosRegionId);
            fromFrontend.Should().Contain(HiddenRegionsHelper.BackendBiosRegionId);

            var fromBackend = HiddenRegionsHelper.ParseHiddenRegions("99");
            fromBackend.Should().Contain(HiddenRegionsHelper.FrontendBiosRegionId);
            fromBackend.Should().Contain(HiddenRegionsHelper.BackendBiosRegionId);
        }

        [Test]
        public void should_normalize_deduplicate_sort_and_ignore_invalid_tokens()
        {
            var normalized = HiddenRegionsHelper.NormalizeHiddenRegionsString("99, 6, invalid, 0, -1, 42, 6, 3");

            normalized.Should().Be("-1,0,3,6");
        }

        [Test]
        public void should_check_config_service_hidden_regions_and_bios()
        {
            var config = new Mock<IConfigService>();
            config.Setup(c => c.HiddenRegions).Returns("-1,6,8");

            HiddenRegionsHelper.IsBiosHidden(config.Object).Should().BeTrue();
            HiddenRegionsHelper.IsRegionHidden(config.Object, 99).Should().BeTrue();
            HiddenRegionsHelper.IsRegionHidden(config.Object, -1).Should().BeTrue();
            HiddenRegionsHelper.IsRegionHidden(config.Object, 6).Should().BeTrue();
            HiddenRegionsHelper.IsRegionHidden(config.Object, 8).Should().BeTrue();
            HiddenRegionsHelper.IsRegionHidden(config.Object, 1).Should().BeFalse();
        }
    }
}
