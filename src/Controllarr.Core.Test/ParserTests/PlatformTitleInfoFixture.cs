using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.ParserTests
{
    [TestFixture]
    public class PlatformTitleInfoFixture : CoreTest
    {
        [Test]
        public void should_have_year_zero_when_title_doesnt_have_a_year()
        {
            const string title = "Super.Mario.64.S01E01.[No-Intro]-Mercury";

            var result = Parser.Parser.ParseTitle(title).SeriesTitleInfo;

            result.Year.Should().Be(0);
        }

        [Test]
        public void should_have_same_title_for_title_and_title_without_year_when_title_doesnt_have_a_year()
        {
            const string title = "Super.Mario.64.S01E01.[No-Intro]-Mercury";

            var result = Parser.Parser.ParseTitle(title).SeriesTitleInfo;

            result.Title.Should().Be(result.TitleWithoutYear);
        }

        [Test]
        public void should_have_year_when_title_has_a_year()
        {
            const string title = "Nintendo.DS.2004.S01E01.[No-Intro]-Mercury";

            var result = Parser.Parser.ParseTitle(title).SeriesTitleInfo;

            result.Year.Should().Be(2004);
        }

        [Test]
        public void should_have_year_in_title_when_title_has_a_year()
        {
            const string title = "Nintendo.DS.2004.S01E01.[No-Intro]-Mercury";

            var result = Parser.Parser.ParseTitle(title).SeriesTitleInfo;

            result.Title.Should().Be("Nintendo DS 2004");
        }

        [Test]
        public void should_title_without_year_should_not_contain_year()
        {
            const string title = "Nintendo.DS.2004.S01E01.[No-Intro]-Mercury";

            var result = Parser.Parser.ParseTitle(title).SeriesTitleInfo;

            result.TitleWithoutYear.Should().Be("Nintendo DS");
        }
    }
}
