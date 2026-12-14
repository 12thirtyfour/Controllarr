using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Games;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.InternetArchive;
using NzbDrone.Core.Indexers.Lexaloffle;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.LexaloffleTests
{
    [TestFixture]
    public class LexaloffleIndexerFixture : CoreTest<LexaloffleIndexer>
    {
        [Test]
        public void should_parse_lexaloffle_bbs_cart_entries_into_p8_png_releases()
        {
            var settings = new LexaloffleIndexerSettings();
            var parser = new LexaloffleParser(settings);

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

            var response = new IndexerResponse(
                new IndexerRequest(new HttpRequest("https://www.lexaloffle.com/bbs/lister.php?use_hxc=1&cat=7&sub=2&mode=carts&search=Celeste")),
                new HttpResponse(
                    new HttpRequest("https://www.lexaloffle.com/bbs/lister.php?use_hxc=1&cat=7&sub=2&mode=carts&search=Celeste"),
                    new HttpHeader(),
                    html));

            var releases = parser.ParseResponse(response);

            releases.Should().HaveCount(2);
            releases[0].Guid.Should().Be("lexaloffle-11722");
            releases[0].Title.Should().Be("Celeste (PICO-8).p8.png");
            releases[0].DownloadUrl.Should().Be("https://www.lexaloffle.com/bbs/get_cart.php?cat=7&lid=11722");
            releases[0].InfoUrl.Should().Be("https://www.lexaloffle.com/bbs/?tid=2145");
            releases[0].Container.Should().Be("p8.png");

            releases[1].Title.Should().Be("Celeste 2: Lani's Trek (PICO-8).p8.png");
        }

        [Test]
        public void should_generate_requests_only_for_pico8_platform()
        {
            var generator = new LexaloffleRequestGenerator
            {
                Settings = new LexaloffleIndexerSettings()
            };

            var pico8 = Builder<Platform>.CreateNew()
                .With(p => p.Id = 276)
                .With(p => p.Title = "PICO-8")
                .With(p => p.TitleSlug = "pico8")
                .Build();

            var celeste = Builder<Game>.CreateNew()
                .With(g => g.Id = 1)
                .With(g => g.Title = "Celeste (World)")
                .Build();

            var picoChain = generator.GetSearchRequests(new SingleEpisodeSearchCriteria
            {
                Series = pico8,
                Episodes = new List<Game> { celeste }
            });

            var picoRequests = picoChain.GetAllTiers().SelectMany(t => t).ToList();
            picoRequests.Should().ContainSingle();
            picoRequests[0].Url.ToString().Should().Contain("lister.php").And.Contain("search=Celeste");

            var snes = Builder<Platform>.CreateNew()
                .With(p => p.Id = 231)
                .With(p => p.Title = "Super Nintendo Entertainment System")
                .With(p => p.TitleSlug = "snes")
                .Build();

            var snesChain = generator.GetSearchRequests(new SingleEpisodeSearchCriteria
            {
                Series = snes,
                Episodes = new List<Game> { celeste }
            });

            snesChain.GetAllTiers().SelectMany(t => t).Should().BeEmpty();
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
