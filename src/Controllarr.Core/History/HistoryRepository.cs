using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.History
{
    public interface IHistoryRepository : IBasicRepository<GameHistory>
    {
        GameHistory MostRecentForEpisode(int gameId);
        List<GameHistory> FindByEpisodeId(int gameId);
        GameHistory MostRecentForDownloadId(string downloadId);
        List<GameHistory> FindByDownloadId(string downloadId);
        List<GameHistory> GetBySeries(int platformId, GameHistoryEventType? eventType);
        List<GameHistory> GetBySeason(int platformId, int regionNumber, GameHistoryEventType? eventType);
        List<GameHistory> GetByEpisode(int gameId, GameHistoryEventType? eventType);
        List<GameHistory> FindDownloadHistory(int idSeriesId, QualityModel quality);
        void DeleteForSeries(List<int> platformIds);
        List<GameHistory> Since(DateTime date, GameHistoryEventType? eventType);
        PagingSpec<GameHistory> GetPaged(PagingSpec<GameHistory> pagingSpec, int[] languages, int[] qualities);
    }

    public class HistoryRepository : BasicRepository<GameHistory>, IHistoryRepository
    {
        public HistoryRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public GameHistory MostRecentForEpisode(int gameId)
        {
            return Query(h => h.GameId == gameId).MaxBy(h => h.Date);
        }

        public List<GameHistory> FindByEpisodeId(int gameId)
        {
            return Query(h => h.GameId == gameId)
                        .OrderByDescending(h => h.Date)
                        .ToList();
        }

        public GameHistory MostRecentForDownloadId(string downloadId)
        {
            return Query(h => h.DownloadId == downloadId).MaxBy(h => h.Date);
        }

        public List<GameHistory> FindByDownloadId(string downloadId)
        {
            return Query(h => h.DownloadId == downloadId);
        }

        public List<GameHistory> GetBySeries(int platformId, GameHistoryEventType? eventType)
        {
            var builder = Builder().Join<GameHistory, Platform>((h, a) => h.PlatformId == a.Id)
                                   .Join<GameHistory, Game>((h, a) => h.GameId == a.Id)
                                   .Where<GameHistory>(h => h.PlatformId == platformId);

            if (eventType.HasValue)
            {
                builder.Where<GameHistory>(h => h.EventType == eventType);
            }

            return Query(builder).OrderByDescending(h => h.Date).ToList();
        }

        public List<GameHistory> GetBySeason(int platformId, int regionNumber, GameHistoryEventType? eventType)
        {
            var builder = Builder()
                .Join<GameHistory, Game>((h, a) => h.GameId == a.Id)
                .Join<GameHistory, Platform>((h, a) => h.PlatformId == a.Id)
                .Where<GameHistory>(h => h.PlatformId == platformId && h.Game.RegionNumber == regionNumber);

            if (eventType.HasValue)
            {
                builder.Where<GameHistory>(h => h.EventType == eventType);
            }

            return _database.QueryJoined<GameHistory, Game>(
                builder,
                (history, episode) =>
                {
                    history.Game = episode;
                    return history;
                }).OrderByDescending(h => h.Date).ToList();
        }

        public List<GameHistory> GetByEpisode(int gameId, GameHistoryEventType? eventType)
        {
            var builder = Builder()
                .Join<GameHistory, Platform>((h, a) => h.PlatformId == a.Id)
                .Join<GameHistory, Game>((h, a) => h.GameId == a.Id)
                .Where<GameHistory>(h => h.GameId == gameId);

            if (eventType.HasValue)
            {
                builder.Where<GameHistory>(h => h.EventType == eventType);
            }

            return Query(builder).OrderByDescending(h => h.Date).ToList();
        }

        public List<GameHistory> FindDownloadHistory(int idSeriesId, QualityModel quality)
        {
            return Query(h =>
                 h.PlatformId == idSeriesId &&
                 h.Quality == quality &&
                 (h.EventType == GameHistoryEventType.Grabbed ||
                 h.EventType == GameHistoryEventType.DownloadFailed ||
                 h.EventType == GameHistoryEventType.DownloadFolderImported))
                 .ToList();
        }

        public void DeleteForSeries(List<int> platformIds)
        {
            Delete(c => platformIds.Contains(c.PlatformId));
        }

        public List<GameHistory> Since(DateTime date, GameHistoryEventType? eventType)
        {
            var builder = Builder()
                .Join<GameHistory, Platform>((h, a) => h.PlatformId == a.Id)
                .Join<GameHistory, Game>((h, a) => h.GameId == a.Id)
                .Where<GameHistory>(x => x.Date >= date);

            if (eventType.HasValue)
            {
                builder.Where<GameHistory>(h => h.EventType == eventType);
            }

            return _database.QueryJoined<GameHistory, Platform, Game>(builder, (history, series, episode) =>
            {
                history.Platform = series;
                history.Game = episode;
                return history;
            }).OrderBy(h => h.Date).ToList();
        }

        public PagingSpec<GameHistory> GetPaged(PagingSpec<GameHistory> pagingSpec, int[] languages, int[] qualities)
        {
            var sortingByQuality = string.Equals(pagingSpec.SortKey, "quality", StringComparison.OrdinalIgnoreCase);
            var customSortExpression = sortingByQuality ? "COALESCE(\"r\".\"Score\", -1)" : null;

            pagingSpec.Records = GetPagedRecords(PagedBuilder(languages, qualities, sortingByQuality), pagingSpec, PagedQuery, customSortExpression);

            var countTemplate = $"SELECT COUNT(*) FROM (SELECT /**select**/ FROM \"{TableMapping.Mapper.TableNameMapping(typeof(GameHistory))}\" /**join**/ /**innerjoin**/ /**leftjoin**/ /**where**/ /**groupby**/ /**having**/) AS \"Inner\"";
            pagingSpec.TotalRecords = GetPagedRecordCount(PagedBuilder(languages, qualities, sortingByQuality).Select(typeof(GameHistory)), pagingSpec, countTemplate);

            return pagingSpec;
        }

        private SqlBuilder PagedBuilder(int[] languages, int[] qualities, bool joinQualityRanks)
        {
            var builder = Builder()
                .Join<GameHistory, Platform>((h, a) => h.PlatformId == a.Id)
                .Join<GameHistory, Game>((h, a) => h.GameId == a.Id);

            if (joinQualityRanks)
            {
                var qualityIdExpr = _database.DatabaseType == DatabaseType.PostgreSQL
                    ? "(\"History\".\"Quality\"::jsonb ->> 'quality')::int"
                    : "json_extract(\"History\".\"Quality\", '$.quality')";

                builder.LeftJoin(
                    $"\"QualityProfileQualityRanks\" AS \"r\" " +
                    $"ON \"r\".\"ProfileId\" = \"Platforms\".\"QualityProfileId\" " +
                    $"AND \"r\".\"QualityId\" = {qualityIdExpr}");
            }

            if (languages is { Length: > 0 })
            {
                builder.Where($"({BuildLanguageWhereClause(languages)})");
            }

            if (qualities is { Length: > 0 })
            {
                builder.Where($"({BuildQualityWhereClause(qualities)})");
            }

            return builder;
        }

        protected override IEnumerable<GameHistory> PagedQuery(SqlBuilder builder) =>
            _database.QueryJoined<GameHistory, Platform, Game>(builder, (history, series, episode) =>
            {
                history.Platform = series;
                history.Game = episode;
                return history;
            });

        private string BuildLanguageWhereClause(int[] languages)
        {
            var tableName = TableMapping.Mapper.TableNameMapping(typeof(GameHistory));
            var charFunc = _database.DatabaseType == DatabaseType.PostgreSQL ? "CHR" : "CHAR";
            var clauses = new List<string>();

            foreach (var language in languages)
            {
                // There are 4 different types of values we should see:
                // - Not the last value in the array
                // - When it's the last value in the array and on different OSes
                // - When it was converted from a single language

                clauses.Add($"\"{tableName}\".\"Languages\" LIKE '[% {language},%]'");
                clauses.Add($"\"{tableName}\".\"Languages\" LIKE '[% {language}' || {charFunc}(13) || '%]'");
                clauses.Add($"\"{tableName}\".\"Languages\" LIKE '[% {language}' || {charFunc}(10) || '%]'");
                clauses.Add($"\"{tableName}\".\"Languages\" LIKE '[{language}]'");
            }

            return $"({string.Join(" OR ", clauses)})";
        }

        private string BuildQualityWhereClause(int[] qualities)
        {
            var tableName = TableMapping.Mapper.TableNameMapping(typeof(GameHistory));
            var qualityColumn = _database.DatabaseType == DatabaseType.PostgreSQL
                ? $"CAST(\"{tableName}\".\"Quality\" AS text)"
                : $"\"{tableName}\".\"Quality\"";

            var clauses = new List<string>();

            foreach (var quality in qualities)
            {
                clauses.Add($"({qualityColumn} LIKE '%_quality_: {quality},%' OR {qualityColumn} LIKE '%_quality_:{quality},%')");
            }

            return $"({string.Join(" OR ", clauses)})";
        }
    }
}
