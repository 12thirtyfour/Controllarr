using System.Data;
using Controllarr.Core.Datastore.Converters;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Datastore.Converters
{
    [TestFixture]
    public class EmbeddedDocumentConverterFixture : CoreTest
    {
        private static string Serialize(ParsedGameInfo parsedEpisodeInfo)
        {
            var converter = new EmbeddedDocumentConverter<ParsedGameInfo>();
            var parameter = new Mock<IDbDataParameter>();
            parameter.SetupProperty(p => p.Value);

            converter.SetValue(parameter.Object, parsedEpisodeInfo);

            return (string)parameter.Object.Value;
        }

        private static ParsedGameInfo Deserialize(string json)
        {
            return new EmbeddedDocumentConverter<ParsedGameInfo>().Parse(json);
        }

        [Test]
        public void should_round_trip_season_numbers_for_a_multi_season_pack()
        {
            var parsedEpisodeInfo = new ParsedGameInfo
            {
                SeriesTitle = "Series Title",
                SeasonNumbers = [1, 2, 3],
                FullSeason = true
            };

            var json = Serialize(parsedEpisodeInfo);
            var result = Deserialize(json);

            result.SeasonNumbers.Should().Equal(1, 2, 3);
            result.IsMultiSeason.Should().BeTrue();
        }

        [Test]
        public void should_populate_season_numbers_from_legacy_season_number_json()
        {
            var json = "{\"seriesTitle\":\"Series Title\",\"seasonNumber\":2,\"fullSeason\":true}";

            var result = Deserialize(json);

            result.SeasonNumbers.Should().Equal(2);
            result.SeasonNumber.Should().Be(2);
            result.IsMultiSeason.Should().BeFalse();
        }
    }
}
