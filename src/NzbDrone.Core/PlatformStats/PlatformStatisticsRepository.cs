using System;
using System.Collections.Generic;
using System.Linq;
using Dapper;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.PlatformStats
{
    public interface IPlatformStatisticsRepository
    {
        List<SeasonStatistics> SeriesStatistics();
        List<SeasonStatistics> SeriesStatistics(int seriesId);
    }

    public interface ISeriesStatisticsRepository : IPlatformStatisticsRepository
    {
    }

    public class PlatformStatisticsRepository : ISeriesStatisticsRepository
    {
        private const string _selectEpisodesTemplate = "SELECT /**select**/ FROM \"Games\" /**join**/ /**innerjoin**/ /**leftjoin**/ /**where**/ /**groupby**/ /**having**/ /**orderby**/";
        private const string _selectEpisodeFilesTemplate = "SELECT /**select**/ FROM \"RomFiles\" /**join**/ /**innerjoin**/ /**leftjoin**/ /**where**/ /**groupby**/ /**having**/ /**orderby**/";

        private readonly IMainDatabase _database;

        public PlatformStatisticsRepository(IMainDatabase database)
        {
            _database = database;
        }

        public List<SeasonStatistics> SeriesStatistics()
        {
            var time = DateTime.UtcNow;
            return MapResults(Query(GamesBuilder(time), _selectEpisodesTemplate),
                Query(RomFilesBuilder(), _selectEpisodeFilesTemplate));
        }

        public List<SeasonStatistics> SeriesStatistics(int seriesId)
        {
            var time = DateTime.UtcNow;

            return MapResults(Query(GamesBuilder(time).Where<Game>(x => x.PlatformId == seriesId), _selectEpisodesTemplate),
                Query(RomFilesBuilder().Where<RomFile>(x => x.PlatformId == seriesId), _selectEpisodeFilesTemplate));
        }

        private List<SeasonStatistics> MapResults(List<SeasonStatistics> episodesResult, List<SeasonStatistics> filesResult)
        {
            episodesResult.ForEach(e =>
            {
                var file = filesResult.SingleOrDefault(f => f.SeriesId == e.SeriesId & f.SeasonNumber == e.SeasonNumber);

                e.SizeOnDisk = file?.SizeOnDisk ?? 0;
                e.ReleaseGroupsString = file?.ReleaseGroupsString;
                e.ReleaseTypesString = file?.ReleaseTypesString;
                e.EpisodeFileQualitiesString = file?.EpisodeFileQualitiesString;
            });

            return episodesResult;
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
            .Select($@"""Games"".""PlatformId"" AS SeriesId,
                             ""Games"".""RegionNumber"" AS SeasonNumber,
                             COUNT(*) AS TotalEpisodeCount,
                             SUM(CASE WHEN ""ReleaseDateUtc"" <= @currentDate OR ""RomFileId"" > 0 THEN 1 ELSE 0 END) AS AvailableEpisodeCount,
                             SUM(CASE WHEN ""Monitored"" = {trueIndicator} OR ""RomFileId"" > 0 THEN 1 ELSE 0 END) AS EpisodeCount,
                             SUM(CASE WHEN ""RomFileId"" > 0 THEN 1 ELSE 0 END) AS EpisodeFileCount,
                             SUM(CASE WHEN ""Monitored"" = {trueIndicator} THEN 1 ELSE 0 END) AS MonitoredEpisodeCount,
                             MIN(CASE WHEN ""ReleaseDateUtc"" < @currentDate OR ""ReleaseDateUtc"" < '1970-01-01' OR ""Monitored"" = {falseIndicator} THEN NULL ELSE ""ReleaseDateUtc"" END) AS NextAiringString,
                             MAX(CASE WHEN ""ReleaseDateUtc"" >= @currentDate OR ""ReleaseDateUtc"" < '1970-01-01' OR ""Monitored"" = {falseIndicator} THEN NULL ELSE ""ReleaseDateUtc"" END) AS PreviousAiringString,
                             MAX(""ReleaseDate"") AS LastAiredString",
                parameters)
            .GroupBy<Game>(x => x.PlatformId)
            .GroupBy<Game>(x => x.RegionNumber);
        }

        private SqlBuilder RomFilesBuilder()
        {
            if (_database.DatabaseType == DatabaseType.SQLite)
            {
                return new SqlBuilder(_database.DatabaseType)
                .Select(@"""PlatformId"" AS SeriesId,
                            ""RegionNumber"" AS SeasonNumber,
                            SUM(COALESCE(""Size"", 0)) AS SizeOnDisk,
                            GROUP_CONCAT(""ReleaseGroup"", '|') AS ReleaseGroupsString,
                            GROUP_CONCAT(""ReleaseType"", '|') AS ReleaseTypesString,
                            GROUP_CONCAT(JSON_EXTRACT(""Quality"", '$.quality'), '|') AS EpisodeFileQualitiesString")
                .GroupBy<RomFile>(x => x.PlatformId)
                .GroupBy<RomFile>(x => x.RegionNumber);
            }

            return new SqlBuilder(_database.DatabaseType)
                .Select(@"""PlatformId"" AS SeriesId,
                            ""RegionNumber"" AS SeasonNumber,
                            SUM(COALESCE(""Size"", 0)) AS SizeOnDisk,
                            string_agg(DISTINCT ""ReleaseGroup"", '|') AS ReleaseGroupsString,
                            string_agg(DISTINCT ""ReleaseType""::text, '|') AS ReleaseTypesString,
                            string_agg(DISTINCT ""Quality""::json->>'quality', '|') AS EpisodeFileQualitiesString")
                .GroupBy<RomFile>(x => x.PlatformId)
                .GroupBy<RomFile>(x => x.RegionNumber);
        }
    }

    public class SeriesStatisticsRepository : PlatformStatisticsRepository
    {
        public SeriesStatisticsRepository(IMainDatabase database)
            : base(database)
        {
        }
    }
}
