using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.ParserTests
{
    [TestFixture]
    public class ValidateParsedGameInfoFixture : CoreTest
    {
        private ParsedGameInfo _parsedGameInfo;
        private Platform _platform;

        [SetUp]
        public void Setup()
        {
            _parsedGameInfo = Builder<ParsedGameInfo>.CreateNew()
                                                        .With(p => p.ReleaseDate = null)
                                                        .Build();

            _platform = Builder<Platform>.CreateNew()
                                       .With(s => s.SeriesType = SeriesTypes.Standard)
                                       .Build();
        }

        private void GivenDatedParsedGameInfo()
        {
            _parsedGameInfo.ReleaseDate = "2018-05-21";
        }

        [Test]
        public void should_return_true_if_game_info_is_not_dated()
        {
            ValidateParsedGameInfo.ValidateForPlatformType(_parsedGameInfo, _platform).Should().BeTrue();
            ExceptionVerification.ExpectedWarns(0);
        }

        [Test]
        public void should_return_true_if_game_info_is_dated_for_standard_platform()
        {
            GivenDatedParsedGameInfo();

            ValidateParsedGameInfo.ValidateForPlatformType(_parsedGameInfo, _platform).Should().BeTrue();
            ExceptionVerification.ExpectedWarns(0);
        }
    }
}
