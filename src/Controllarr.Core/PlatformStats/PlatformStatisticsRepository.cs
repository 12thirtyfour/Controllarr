using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Dapper;

namespace Controllarr.Core.PlatformStats
{
    public interface IPlatformStatisticsRepository
    {
        List<SeasonStatistics> SeriesStatistics();
        List<SeasonStatistics> SeriesStatistics(int platformId);
    }

    public class PlatformStatisticsRepository : IPlatformStatisticsRepository
    {
        private const string _selectGamesTemplate = "SELECT /**select**/ FROM \"Games\" /**join**/ /**innerjoin**/ /**leftjoin**/ /**where**/ /**groupby**/ /**having**/ /**orderby**/";
        private const string _selectRomFilesTemplate = "SELECT /**select**/ FROM \"RomFiles\" /**join**/ /**innerjoin**/ /**leftjoin**/ /**where**/ /**groupby**/ /**having**/ /**orderby**/";

        private readonly IMainDatabase _database;

        public PlatformStatisticsRepository(IMainDatabase database)
        {
            _database = database;
        }

        public List<SeasonStatistics> SeriesStatistics()
        {
            var time = DateTime.UtcNow;
            return MapResults(Query(GamesBuilder(time), _selectGamesTemplate),
                Query(RomFilesBuilder(), _selectRomFilesTemplate));
        }

        public List<SeasonStatistics> SeriesStatistics(int platformId)
        {
            var time = DateTime.UtcNow;

            return MapResults(Query(GamesBuilder(time).Where<Game>(x => x.PlatformId == platformId), _selectGamesTemplate),
                Query(RomFilesBuilder().Where<RomFile>(x => x.PlatformId == platformId), _selectRomFilesTemplate));
        }

        private List<SeasonStatistics> MapResults(List<SeasonStatistics> gamesResult, List<SeasonStatistics> filesResult)
        {
            gamesResult.ForEach(e =>
            {
                var file = filesResult.SingleOrDefault(f => f.PlatformId == e.PlatformId & f.RegionNumber == e.RegionNumber);

                e.SizeOnDisk = file?.SizeOnDisk ?? 0;
                e.ReleaseGroupsString = file?.ReleaseGroupsString;
                e.ReleaseTypesString = file?.ReleaseTypesString;
                e.EpisodeFileQualitiesString = file?.EpisodeFileQualitiesString;
            });

            return gamesResult;
        }

        private List<SeasonStatistics> Query(SqlBuilder builder, string template)
        {
            var sql = builder.AddTemplate(template).LogQuery();

            using (var conn = _database.OpenConnection())
            {
                return conn.Query<SeasonStatistics>(sql.RawSql, sql.Parameters).ToList();
            }
        }

        private SqlBuilder GamesBuilder(DateTime currentDate)
        {
            var parameters = new DynamicParameters();
            parameters.Add("currentDate", currentDate, null);

            var trueIndicator = _database.DatabaseType == DatabaseType.PostgreSQL ? "true" : "1";
            var falseIndicator = _database.DatabaseType == DatabaseType.PostgreSQL ? "false" : "0";

            return new SqlBuilder(_database.DatabaseType)
            .Select($@"""Games"".""PlatformId"" AS PlatformId,
                             ""Games"".""RegionNumber"" AS RegionNumber,
                             COUNT(*) AS TotalEpisodeCount,
                             SUM(CASE WHEN ""ReleaseDateUtc"" <= @currentDate OR ""RomFileId"" > 0 THEN 1 ELSE 0 END) AS AvailableEpisodeCount,
                             SUM(CASE WHEN ""Monitored"" = {trueIndicator} OR ""RomFileId"" > 0 THEN 1 ELSE 0 END) AS EpisodeCount,
                             SUM(CASE WHEN ""RomFileId"" > 0 THEN 1 ELSE 0 END) AS EpisodeFileCount,
                             SUM(CASE WHEN ""Monitored"" = {trueIndicator} THEN 1 ELSE 0 END) AS MonitoredEpisodeCount,
                             MIN(CASE WHEN ""ReleaseDateUtc"" < @currentDate OR ""ReleaseDateUtc"" < '1970-01-01' OR ""Monitored"" = {falseIndicator} THEN NULL ELSE ""ReleaseDateUtc"" END) AS NextReleaseString,
                             MAX(CASE WHEN ""ReleaseDateUtc"" >= @currentDate OR ""ReleaseDateUtc"" < '1970-01-01' OR ""Monitored"" = {falseIndicator} THEN NULL ELSE ""ReleaseDateUtc"" END) AS PreviousReleaseString,
                             MAX(""ReleaseDate"") AS LastReleasedString",
                parameters)
            .GroupBy<Game>(x => x.PlatformId)
            .GroupBy<Game>(x => x.RegionNumber);
        }

        private SqlBuilder RomFilesBuilder()
        {
            if (_database.DatabaseType == DatabaseType.SQLite)
            {
                return new SqlBuilder(_database.DatabaseType)
                .Select(@"""PlatformId"" AS PlatformId,
                            ""RegionNumber"" AS RegionNumber,
                            SUM(COALESCE(""Size"", 0)) AS SizeOnDisk,
                            GROUP_CONCAT(""ReleaseGroup"", '|') AS ReleaseGroupsString,
                            GROUP_CONCAT(""ReleaseType"", '|') AS ReleaseTypesString,
                            GROUP_CONCAT(JSON_EXTRACT(""Quality"", '$.quality'), '|') AS EpisodeFileQualitiesString")
                .GroupBy<RomFile>(x => x.PlatformId)
                .GroupBy<RomFile>(x => x.RegionNumber);
            }

            return new SqlBuilder(_database.DatabaseType)
                .Select(@"""PlatformId"" AS PlatformId,
                            ""RegionNumber"" AS RegionNumber,
                            SUM(COALESCE(""Size"", 0)) AS SizeOnDisk,
                            string_agg(DISTINCT ""ReleaseGroup"", '|') AS ReleaseGroupsString,
                            string_agg(DISTINCT ""ReleaseType""::text, '|') AS ReleaseTypesString,
                            string_agg(DISTINCT ""Quality""::json->>'quality', '|') AS EpisodeFileQualitiesString")
                .GroupBy<RomFile>(x => x.PlatformId)
                .GroupBy<RomFile>(x => x.RegionNumber);
        }
    }
}
