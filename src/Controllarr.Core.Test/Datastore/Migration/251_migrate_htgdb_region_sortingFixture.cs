using System;
using System.Linq;
using Controllarr.Common.Serializer;
using Controllarr.Core.Datastore.Migration;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using Dapper;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class migrate_htgdb_region_sortingFixture : MigrationTest<migrate_htgdb_region_sorting>
    {
        [Test]
        public void should_merge_aftermarket_and_rename_sort_regions_to_htgdb_order()
        {
            var legacySeasonsJson = new JArray(
                new JObject { ["seasonNumber"] = 0, ["monitored"] = false, ["title"] = "Unlicensed" },
                new JObject { ["seasonNumber"] = 1, ["monitored"] = true, ["title"] = "USA" },
                new JObject { ["seasonNumber"] = 2, ["monitored"] = true, ["title"] = "Europe" },
                new JObject { ["seasonNumber"] = 3, ["monitored"] = false, ["title"] = "Japan" },
                new JObject { ["seasonNumber"] = 4, ["monitored"] = false, ["title"] = "World" },
                new JObject { ["seasonNumber"] = 5, ["monitored"] = false, ["title"] = "Homebrew" },
                new JObject { ["seasonNumber"] = 6, ["monitored"] = false, ["title"] = "ROM Hacks" },
                new JObject { ["seasonNumber"] = 7, ["monitored"] = false, ["title"] = "Test & Utilities" },
                new JObject { ["seasonNumber"] = 8, ["monitored"] = false, ["title"] = "Magazines & Books" },
                new JObject { ["seasonNumber"] = 9, ["monitored"] = false, ["title"] = "Translations" },
                new JObject { ["seasonNumber"] = 10, ["monitored"] = true, ["title"] = "Aftermarket" }).ToJson();

            var db = WithDapperMigrationTestDb(c =>
            {
                c.Insert.IntoTable("Platforms").Row(new
                {
                    TvdbId = 1001,
                    TvRageId = 1001,
                    TvMazeId = 0,
                    ImdbId = "tt1001",
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    CleanTitle = "nintendoentertainmentsystem",
                    Status = 1,
                    Images = "[]",
                    Path = @"C:\ROMs\NES",
                    Monitored = true,
                    QualityProfileId = 1,
                    SeasonFolder = true,
                    Runtime = 0,
                    SeriesType = 0,
                    UseSceneNumbering = false,
                    SortTitle = "nintendo entertainment system",
                    Tags = "[]",
                    OriginalLanguage = 1,
                    Seasons = legacySeasonsJson
                });

                c.Insert.IntoTable("Games").Row(new
                {
                    SeriesId = 1,
                    SeasonNumber = 5,
                    EpisodeNumber = 1,
                    Title = "Blade Buster",
                    Monitored = false,
                    UnverifiedSceneNumbering = false,
                    Runtime = 0
                });

                c.Insert.IntoTable("Games").Row(new
                {
                    SeriesId = 1,
                    SeasonNumber = 10,
                    EpisodeNumber = 1,
                    Title = "Micro Mages",
                    Monitored = true,
                    UnverifiedSceneNumbering = false,
                    Runtime = 0
                });

                c.Insert.IntoTable("RomFiles").Row(new
                {
                    SeriesId = 1,
                    SeasonNumber = 10,
                    RelativePath = "Aftermarket/Micro Mages.nes",
                    Size = 64 * 1024L,
                    DateAdded = DateTime.UtcNow,
                    Quality = new QualityModel(Quality.NoIntroVerified).ToJson(),
                    Languages = "[1]"
                });
            });

            var games = db.Query<(int Id, int SeasonNumber, int EpisodeNumber, string Title)>(
                "SELECT \"Id\", \"SeasonNumber\", \"EpisodeNumber\", \"Title\" FROM \"Games\" ORDER BY \"Id\"").ToList();

            games.Should().HaveCount(2);
            games.All(g => g.SeasonNumber == 5).Should().BeTrue();
            games.Select(g => g.EpisodeNumber).Should().OnlyHaveUniqueItems();
            games[0].EpisodeNumber.Should().Be(1);
            games[1].EpisodeNumber.Should().Be(2);

            var romFiles = db.Query<int>("SELECT \"SeasonNumber\" FROM \"RomFiles\"").ToList();
            romFiles.Should().Equal(5);

            var seasonsRaw = db.QuerySingle<string>("SELECT \"Seasons\" FROM \"Platforms\" WHERE \"Id\" = 1");
            var seasons = JArray.Parse(seasonsRaw).OfType<JObject>().ToList();

            seasons.Select(s => s["seasonNumber"]?.Value<int>()).Should().Equal(1, 2, 3, 4, 0, 5, 9, 6, 7, 8);
            seasons.Select(s => s["title"]?.Value<string>()).Should().Equal(
                "US",
                "EUR",
                "JPN",
                "Other Regions",
                "Unlicensed",
                "Aftermarket & Homebrew",
                "Translations",
                "ROM Hacks",
                "Utilities",
                "Magazines & Books");

            seasons.Single(s => s["seasonNumber"]?.Value<int>() == 5)["monitored"]?.Value<bool>().Should().BeTrue();
        }
    }
}
