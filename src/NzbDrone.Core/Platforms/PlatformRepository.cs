using System.Collections.Generic;
using System.Linq;
using Dapper;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Platforms
{
    public interface IPlatformRepository : IBasicRepository<Platform>
    {
    }

    public interface ISeriesRepository : IPlatformRepository
    {
        bool SeriesPathExists(string path);
        Platform FindByTitle(string cleanTitle);
        Platform FindByTitle(string cleanTitle, int year);
        List<Platform> FindByTitleInexact(string cleanTitle);
        Platform FindByTvdbId(int tvdbId);
        Platform FindByTvRageId(int tvRageId);
        Platform FindByImdbId(string imdbId);
        Platform FindByPath(string path);
        Dictionary<int, int> AllSeriesTvdbIds();
        Dictionary<int, string> AllSeriesPaths();
        Dictionary<int, List<int>> AllSeriesTags();
        Dictionary<int, int> AllSeriesQualityProfiles();
    }

    public class PlatformRepository : BasicRepository<Platform>, IPlatformRepository, ISeriesRepository
    {
        public PlatformRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public bool SeriesPathExists(string path)
        {
            return Query(c => c.Path == path).Any();
        }

        public Platform FindByTitle(string cleanTitle)
        {
            cleanTitle = cleanTitle.ToLowerInvariant();

            var series = Query(s => s.CleanOriginalTitle == cleanTitle || s.CleanTitle == cleanTitle)
                                        .ToList();

            return ReturnSingleSeriesOrThrow(PreferCleanTitleMatches(series, cleanTitle));
        }

        public Platform FindByTitle(string cleanTitle, int year)
        {
            cleanTitle = cleanTitle.ToLowerInvariant();

            var series = Query(s => (s.CleanOriginalTitle == cleanTitle || s.CleanTitle == cleanTitle) && s.Year == year).ToList();

            return ReturnSingleSeriesOrThrow(PreferCleanTitleMatches(series, cleanTitle));
        }

        public List<Platform> FindByTitleInexact(string cleanTitle)
        {
            var builder = Builder().Where($"(instr(@cleanTitle, \"Platforms\".\"CleanOriginalTitle\") OR instr(@cleanTitle, \"Platforms\".\"CleanTitle\"))", new { cleanTitle = cleanTitle });

            if (_database.DatabaseType == DatabaseType.PostgreSQL)
            {
                builder = Builder().Where($"((strpos(@cleanTitle, \"Platforms\".\"CleanOriginalTitle\") > 0) OR (strpos(@cleanTitle, \"Platforms\".\"CleanTitle\") > 0))", new { cleanTitle = cleanTitle });
            }

            return Query(builder).ToList();
        }

        public Platform FindByTvdbId(int tvdbId)
        {
            return Query(s => s.TvdbId == tvdbId).SingleOrDefault();
        }

        public Platform FindByTvRageId(int tvRageId)
        {
            return Query(s => s.TvRageId == tvRageId).SingleOrDefault();
        }

        public Platform FindByImdbId(string imdbId)
        {
            return Query(s => s.ImdbId == imdbId).SingleOrDefault();
        }

        public Platform FindByPath(string path)
        {
            return Query(s => s.Path == path)
                        .FirstOrDefault();
        }

        public Dictionary<int, int> AllSeriesTvdbIds()
        {
            using (var conn = _database.OpenConnection())
            {
                var strSql = "SELECT \"Id\" AS Key, \"TvdbId\" AS Value FROM \"Platforms\"";
                return conn.Query<KeyValuePair<int, int>>(strSql).ToDictionary(x => x.Key, x => x.Value);
            }
        }

        public Dictionary<int, string> AllSeriesPaths()
        {
            using (var conn = _database.OpenConnection())
            {
                var strSql = "SELECT \"Id\" AS Key, \"Path\" AS Value FROM \"Platforms\"";
                return conn.Query<KeyValuePair<int, string>>(strSql).ToDictionary(x => x.Key, x => x.Value);
            }
        }

        public Dictionary<int, List<int>> AllSeriesTags()
        {
            using (var conn = _database.OpenConnection())
            {
                var strSql = "SELECT \"Id\" AS Key, \"Tags\" AS Value FROM \"Platforms\" WHERE \"Tags\" IS NOT NULL";
                return conn.Query<KeyValuePair<int, List<int>>>(strSql).ToDictionary(x => x.Key, x => x.Value);
            }
        }

        public Dictionary<int, int> AllSeriesQualityProfiles()
        {
            using (var conn = _database.OpenConnection())
            {
                var strSql = "SELECT \"Id\" AS Key, \"QualityProfileId\" AS Value FROM \"Platforms\"";
                return conn.Query<KeyValuePair<int, int>>(strSql).ToDictionary(x => x.Key, x => x.Value);
            }
        }

        private List<Platform> PreferCleanTitleMatches(List<Platform> series, string cleanTitle)
        {
            if (series.Count <= 1)
            {
                return series;
            }

            var exactMatches = series.Where(s => s.CleanTitle == cleanTitle).ToList();

            return exactMatches.Count > 0 ? exactMatches : series;
        }

        private Platform ReturnSingleSeriesOrThrow(List<Platform> series)
        {
            if (series.Count == 0)
            {
                return null;
            }

            if (series.Count == 1)
            {
                return series.First();
            }

            throw new MultipleSeriesFoundException(series, "Expected one series, but found {0}. Matching series: {1}", series.Count, string.Join(", ", series));
        }
    }

    public class SeriesRepository : PlatformRepository
    {
        public SeriesRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }
    }
}
