using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Http;
using Controllarr.Core.Games;
using Controllarr.Core.Indexers.InternetArchive;
using Controllarr.Core.Indexers.Lexaloffle;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.IndexerTests.LexaloffleTests
{
    [TestFixture]
    public class LexaloffleIndexerFixture : CoreTest<LexaloffleSearchService>
    {
        [Test]
        public void should_parse_lexaloffle_bbs_cart_entries_into_p8_png_releases()
        {
            var parser = new LexaloffleParser();

            var html = @"
<div id=""pdat_11722"" class=""pdat"">
  <a href=""?tid=2145"">
    <div style=""padding:10px; display:table; margin:auto"">Celeste</div>
  </a>
</div>
<div id=""pdat_74540"" class=""pdat"">
  <a href=""?tid=37280"">
    <div style=""padding:10px; display:table; margin:auto"">Celeste 2: Lani&#039;s Trek</div>
  </a>
</div>";

            var releases = parser.ParseHtml(html);

            releases.Should().HaveCount(2);
            releases[0].Guid.Should().Be("lexaloffle-11722");
            releases[0].Title.Should().Be("Celeste (PICO-8).p8.png");
            releases[0].DownloadUrl.Should().Be("https://www.lexaloffle.com/bbs/get_cart.php?cat=7&lid=11722");
            releases[0].InfoUrl.Should().Be("https://www.lexaloffle.com/bbs/?tid=2145");
            releases[0].Indexer.Should().Be("Lexaloffle BBS");
            releases[0].Container.Should().Be("p8.png");

            releases[1].Title.Should().Be("Celeste 2: Lani's Trek (PICO-8).p8.png");
        }

        [Test]
        public async Task should_search_lexaloffle_automatically_only_for_pico8_platform()
        {
            var html = @"
<div id=""pdat_11722"" class=""pdat"">
  <a href=""?tid=2145"">
    <div style=""padding:10px; display:table; margin:auto"">Celeste</div>
  </a>
</div>";

            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((HttpRequest req, CancellationToken _) => new HttpResponse(req, new HttpHeader(), html));

            var pico8 = Builder<Platform>.CreateNew()
                .With(p => p.Id = 276)
                .With(p => p.Title = "PICO-8")
                .With(p => p.TitleSlug = "pico8")
                .Build();

            var celeste = Builder<Game>.CreateNew()
                .With(g => g.Id = 1)
                .With(g => g.Title = "Celeste (World)")
                .Build();

            var picoReleases = await Subject.SearchAsync(new SingleEpisodeSearchCriteria
            {
                Series = pico8,
                Episodes = new List<Game> { celeste }
            });

            picoReleases.Should().ContainSingle();
            picoReleases[0].DownloadUrl.Should().Contain("lid=11722");
            Mocker.GetMock<IHttpClient>().Verify(
                c => c.ExecuteAsync(It.Is<HttpRequest>(r => r.Url.ToString().Contains("lister.php") && r.Url.ToString().Contains("search=Celeste")), It.IsAny<CancellationToken>()),
                Times.Once);

            var snes = Builder<Platform>.CreateNew()
                .With(p => p.Id = 231)
                .With(p => p.Title = "Super Nintendo Entertainment System")
                .With(p => p.TitleSlug = "snes")
                .Build();

            var snesReleases = await Subject.SearchAsync(new SingleEpisodeSearchCriteria
            {
                Series = snes,
                Episodes = new List<Game> { celeste }
            });

            snesReleases.Should().BeEmpty();
            Mocker.GetMock<IHttpClient>().Verify(c => c.ExecuteAsync(It.IsAny<HttpRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public void should_emit_uzebox_archive_manifests_in_internet_archive_generator()
        {
            var generator = new InternetArchiveRequestGenerator
            {
                Settings = new InternetArchiveIndexerSettings()
            };

            var uzebox = Builder<Platform>.CreateNew()
                .With(p => p.Id = 279)
                .With(p => p.Title = "Uzebox")
                .With(p => p.TitleSlug = "uzebox")
                .Build();

            var game = Builder<Game>.CreateNew()
                .With(g => g.Id = 658075)
                .With(g => g.Title = "2048")
                .Build();

            var chain = generator.GetSearchRequests(new SingleEpisodeSearchCriteria
            {
                Series = uzebox,
                Episodes = new List<Game> { game }
            });

            var urls = chain.GetAllTiers().SelectMany(t => t).Select(r => r.Url.ToString()).ToList();
            urls.Should().Contain(u => u.Contains("/metadata/uzebox_bt/files"));
            urls.Should().Contain(u => u.Contains("/metadata/pack-roms-uzebox/files"));
        }
    }
}
