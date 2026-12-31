using System.Collections.Generic;
using System.Data;
using System.Linq;
using Controllarr.Common.Serializer;
using Controllarr.Core.Datastore.Migration.Framework;
using Dapper;
using FluentMigrator;
using Newtonsoft.Json.Linq;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(251)]
    public class migrate_htgdb_region_sorting : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            var hasGames = Schema.Table("Games").Exists();
            var hasRomFiles = Schema.Table("RomFiles").Exists();
            var hasPlatforms = Schema.Table("Platforms").Exists();

            Execute.WithConnection((conn, tran) => MigrateRegionsToHtgdb(conn, tran, hasGames, hasRomFiles, hasPlatforms));
        }

        private void MigrateRegionsToHtgdb(IDbConnection conn, IDbTransaction tran, bool hasGames, bool hasRomFiles, bool hasPlatforms)
        {
            if (hasGames)
            {
                var maxBySeries = conn.Query<(int SeriesId, int MaxEp)>(
                        "SELECT \"SeriesId\", COALESCE(MAX(\"EpisodeNumber\"), 0) FROM \"Games\" WHERE \"SeasonNumber\" = 5 GROUP BY \"SeriesId\"",
                        transaction: tran)
                    .ToDictionary(x => x.SeriesId, x => x.MaxEp);

                var gamesToMove = conn.Query<(int Id, int SeriesId, int EpisodeNumber)>(
                        "SELECT \"Id\", \"SeriesId\", \"EpisodeNumber\" FROM \"Games\" WHERE \"SeasonNumber\" = 10 ORDER BY \"SeriesId\", \"EpisodeNumber\"",
                        transaction: tran)
                    .ToList();

                var gameUpdates = new List<object>(gamesToMove.Count);
                foreach (var game in gamesToMove)
                {
                    maxBySeries.TryGetValue(game.SeriesId, out var currentMax);
                    currentMax++;
                    maxBySeries[game.SeriesId] = currentMax;
                    gameUpdates.Add(new { Id = game.Id, EpisodeNumber = currentMax });
                }

                if (gameUpdates.Count > 0)
                {
                    conn.Execute(
                        "UPDATE \"Games\" SET \"SeasonNumber\" = 5, \"EpisodeNumber\" = @EpisodeNumber WHERE \"Id\" = @Id",
                        gameUpdates,
                        transaction: tran);
                }
            }

            if (hasRomFiles)
            {
                conn.Execute("UPDATE \"RomFiles\" SET \"SeasonNumber\" = 5 WHERE \"SeasonNumber\" = 10", transaction: tran);
            }

            if (hasPlatforms)
            {
                var platformUpdates = new List<object>();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = "SELECT \"Id\", \"Seasons\" FROM \"Platforms\"";

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            var id = reader.GetInt32(0);
                            if (reader.IsDBNull(1))
                            {
                                continue;
                            }

                            var rawSeasons = reader.GetString(1);
                            if (string.IsNullOrWhiteSpace(rawSeasons))
                            {
                                continue;
                            }

                            var seasons = JArray.Parse(rawSeasons);
                            var s5 = seasons.FirstOrDefault(s => s["seasonNumber"]?.Value<int>() == 5) as JObject;
                            var s10 = seasons.FirstOrDefault(s => s["seasonNumber"]?.Value<int>() == 10) as JObject;

                            if (s10 != null)
                            {
                                var s10Monitored = s10["monitored"]?.Value<bool>() ?? false;
                                if (s5 != null)
                                {
                                    var s5Monitored = s5["monitored"]?.Value<bool>() ?? false;
                                    s5["monitored"] = s5Monitored || s10Monitored;
                                    seasons.Remove(s10);
                                }
                                else
                                {
                                    s10["seasonNumber"] = 5;
                                    s10["title"] = "Aftermarket & Homebrew";
                                }
                            }

                            foreach (var seasonToken in seasons.OfType<JObject>())
                            {
                                var num = seasonToken["seasonNumber"]?.Value<int>() ?? -1;
                                var canonicalTitle = GetHtgdbTitle(num);
                                if (canonicalTitle != null)
                                {
                                    seasonToken["title"] = canonicalTitle;
                                }
                            }

                            var ordered = new JArray(seasons
                                .OfType<JObject>()
                                .OrderBy(s => GetHtgdbPriority(s["seasonNumber"]?.Value<int>() ?? 99)));

                            platformUpdates.Add(new
                            {
                                Id = id,
                                Seasons = ordered.ToJson()
                            });
                        }
                    }
                }

                if (platformUpdates.Count > 0)
                {
                    conn.Execute(
                        "UPDATE \"Platforms\" SET \"Seasons\" = @Seasons WHERE \"Id\" = @Id",
                        platformUpdates,
                        transaction: tran);
                }
            }
        }

        private static string GetHtgdbTitle(int seasonNumber)
        {
            return seasonNumber switch
            {
                0 => "Unlicensed",
                1 => "US",
                2 => "EUR",
                3 => "JPN",
                4 => "Other Regions",
                5 => "Aftermarket & Homebrew",
                6 => "ROM Hacks",
                7 => "Utilities",
                8 => "Magazines & Books",
                9 => "Translations",
                _ => null
            };
        }

        private static int GetHtgdbPriority(int seasonNumber)
        {
            return seasonNumber switch
            {
                1 => 1,
                2 => 2,
                3 => 3,
                4 => 4,
                0 => 5,
                5 => 6,
                9 => 7,
                6 => 8,
                7 => 9,
                8 => 10,
                _ => 20 + seasonNumber
            };
        }
    }
}
