using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Indexers;
using Controllarr.Core.Indexers.Newznab;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class NewznabPlatformCategoryFilterFixture : CoreTest<NewznabRequestGenerator>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<INewznabCapabilitiesProvider>()
                .Setup(p => p.GetCapabilities(It.IsAny<NewznabSettings>()))
                .Returns(new NewznabCapabilities());

            Subject.Settings = new NewznabSettings
            {
                BaseUrl = "https://indexer.example.com",
                ApiPath = "/api",
                Categories = new[] { 1000, 1010, 1030, 1080, 1090, 1110 }
            };
        }

        [Test]
        public void should_scope_categories_to_generic_console_for_vsmile_and_specific_for_nds()
        {
            var vsmileCriteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "VTech V.Smile", TitleSlug = "vsmile" },
                Episodes = new List<Game> { new Game { Title = "Monsters vs. Aliens" } }
            };

            var vsmileUrl = Subject.GetSearchRequests(vsmileCriteria).GetAllTiers().SelectMany(t => t).First().Url.FullUri;
            vsmileUrl.Should().Contain("cat=1000,1090");
            vsmileUrl.Should().NotContain("1010");
            vsmileUrl.Should().NotContain("1080");

            var ndsCriteria = new SingleEpisodeSearchCriteria
            {
                Series = new Platform { Title = "Nintendo DS", TitleSlug = "nds" },
                Episodes = new List<Game> { new Game { Title = "Monsters vs. Aliens" } }
            };

            var ndsUrl = Subject.GetSearchRequests(ndsCriteria).GetAllTiers().SelectMany(t => t).First().Url.FullUri;
            ndsUrl.Should().Contain("cat=1010,1090");
            ndsUrl.Should().NotContain("1080");
        }

        [Test]
        public void should_reject_nds_category_release_for_vsmile_and_accept_for_nds()
        {
            PlatformCompatibilityValidator.IsReleaseCategoryCompatibleWithPlatform(
                new[] { 1010 },
                null,
                "Monsters vs Aliens",
                "vsmile",
                "VTech V.Smile").Should().BeFalse();

            PlatformCompatibilityValidator.IsReleaseCategoryCompatibleWithPlatform(
                new[] { 1010 },
                null,
                "Monsters vs Aliens",
                "nds",
                "Nintendo DS").Should().BeTrue();

            PlatformCompatibilityValidator.IsReleaseCategoryCompatibleWithPlatform(
                new[] { 1090 },
                null,
                "Monsters vs Aliens",
                "vsmile",
                "VTech V.Smile").Should().BeTrue();

            PlatformCompatibilityValidator.IsReleaseCategoryCompatibleWithPlatform(
                null,
                "Console > NDS",
                "Monsters vs Aliens",
                "vsmile",
                "VTech V.Smile").Should().BeFalse();
        }

        [Test]
        public void should_parse_newznab_categories_and_category_text()
        {
            var xml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<rss version=""2.0"" xmlns:newznab=""http://www.newznab.com/DTD/2010/feeds/attributes/"">
  <channel>
    <item>
      <title>Monsters vs Aliens</title>
      <guid>abc123</guid>
      <link>https://indexer.example.com/getnzb/abc123</link>
      <category>Console &gt; NDS</category>
      <pubDate>Mon, 21 Dec 2026 17:54:00 +0000</pubDate>
      <enclosure url=""https://indexer.example.com/getnzb/abc123"" length=""12345678"" type=""application/x-nzb"" />
      <newznab:attr name=""category"" value=""1000"" />
      <newznab:attr name=""category"" value=""1010"" />
    </item>
  </channel>
</rss>";

            var parser = new NewznabRssParser();
            var response = new IndexerResponse(
                new IndexerRequest("https://indexer.example.com/api", Common.Http.HttpAccept.Rss),
                new Common.Http.HttpResponse(new Common.Http.HttpRequest("https://indexer.example.com/api"), new Common.Http.HttpHeader(), xml));

            var releases = parser.ParseResponse(response).ToList();
            releases.Should().ContainSingle();
            releases[0].Categories.Should().BeEquivalentTo(new[] { 1000, 1010 });
            releases[0].CategoryText.Should().Be("Console > NDS");
        }
    }
}
