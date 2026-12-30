using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Controllarr.Core.Datastore;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Qualities;
using Dapper;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IGameRepository : IBasicRepository<Game>
    {
    }

    public interface IEpisodeRepository : IGameRepository
    {
        Game Find(int platformId, int season, int gameNumber);
        Game Find(int platformId, int absoluteEpisodeNumber);
        List<Game> Find(int platformId, string date);
        List<Game> GetEpisodes(int platformId);
        List<Game> GetEpisodes(int platformId, int regionNumber);
        List<Game> GetEpisodesBySeriesIds(List<int> platformIds);
        List<Game> GetEpisodesBySceneSeason(int platformId, int sceneSeasonNumber);
        List<Game> GetEpisodeByFileId(int fileId);
        List<Game> SearchByTitle(string term, int limit = 15);
        List<Game> EpisodesWithFiles(int platformId);
        PagingSpec<Game> EpisodesWithoutFiles(PagingSpec<Game> pagingSpec, bool includeSpecials, HashSet<int> seriesTags = null);
        PagingSpec<Game> EpisodesWhereCutoffUnmet(PagingSpec<Game> pagingSpec, List<QualitiesBelowCutoff> qualitiesBelowCutoff, bool includeSpecials, HashSet<int> seriesTags = null, List<int> quality = null);
        List<Game> FindEpisodesBySceneNumbering(int platformId, int regionNumber, int gameNumber);
        List<Game> FindEpisodesBySceneNumbering(int platformId, int sceneAbsoluteEpisodeNumber);
        List<Game> EpisodesBetweenDates(DateTime startDate, DateTime endDate, bool includeUnmonitored, bool includeSpecials);
        void SetMonitoredFlat(Game episode, bool monitored);
        void SetMonitoredBySeason(int platformId, int regionNumber, bool monitored);
        void SetMonitored(IEnumerable<int> ids, bool monitored);
        List<int> SetMonitored(int platformId, MonitorTypes monitor, int firstSeason, int lastSeason);
        void SetFileId(Game episode, int fileId);
        void ClearFileId(Game episode, bool unmonitor);
    }

    public class GameRepository : BasicRepository<Game>, IGameRepository, IEpisodeRepository
    {
        private readonly Logger _logger;

        public GameRepository(IMainDatabase database, IEventAggregator eventAggregator, Logger logger)
            : base(database, eventAggregator)
        {
            _logger = logger;
        }

        protected override IEnumerable<Game> PagedQuery(SqlBuilder builder) =>
            _database.QueryJoined<Game, Platform>(builder, (episode, series) =>
            {
                episode.Platform = series;
                return episode;
            });

        public Game Find(int platformId, int season, int gameNumber)
        {
            return Query(s => s.PlatformId == platformId && s.RegionNumber == season && s.GameNumber == gameNumber)
                               .FirstOrDefault();
        }

        public Game Find(int platformId, int absoluteEpisodeNumber)
        {
            return Query(s => s.PlatformId == platformId && s.AbsoluteGameNumber == absoluteEpisodeNumber)
                        .FirstOrDefault();
        }

        public List<Game> Find(int platformId, string date)
        {
            return Query(s => s.PlatformId == platformId && s.ReleaseDate == date).ToList();
        }

        public List<Game> GetEpisodes(int platformId)
        {
            return Query(s => s.PlatformId == platformId).ToList();
        }

        public List<Game> GetEpisodes(int platformId, int regionNumber)
        {
            return Query(s => s.PlatformId == platformId && s.RegionNumber == regionNumber).ToList();
        }

        public List<Game> GetEpisodesBySeriesIds(List<int> platformIds)
        {
            return Query(s => platformIds.Contains(s.PlatformId)).ToList();
        }

        public List<Game> GetEpisodesBySceneSeason(int platformId, int regionNumber)
        {
            return new List<Game>();
        }

        public List<Game> GetEpisodeByFileId(int fileId)
        {
            return Query(e => e.RomFileId == fileId).ToList();
        }

        public List<Game> SearchByTitle(string term, int limit = 15)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                return new List<Game>();
            }

            var clampedLimit = Math.Clamp(limit, 1, 50);
            var trimmed = term.Trim();

            return Query(g => g.Title.Contains(trimmed))
                .OrderByDescending(g => g.RomFileId > 0)
                .ThenByDescending(g => g.Monitored)
                .ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
                .Take(clampedLimit)
                .ToList();
        }

        public List<Game> EpisodesWithFiles(int platformId)
        {
            var builder = Builder()
                .Join<Game, RomFile>((e, ef) => e.RomFileId == ef.Id)
                .Where<Game>(e => e.PlatformId == platformId);

            return _database.QueryJoined<Game, RomFile>(
                builder,
                (episode, romFile) =>
                {
                    episode.RomFile = romFile;
                    return episode;
                }).ToList();
        }

        public PagingSpec<Game> EpisodesWithoutFiles(PagingSpec<Game> pagingSpec, bool includeSpecials, HashSet<int> seriesTags = null)
        {
            var currentTime = DateTime.UtcNow;
            var startingSeasonNumber = 1;

            if (includeSpecials)
            {
                startingSeasonNumber = 0;
            }

            pagingSpec.Records = GetPagedRecords(EpisodesWithoutFilesBuilder(currentTime, startingSeasonNumber, seriesTags), pagingSpec, PagedQuery);
            pagingSpec.TotalRecords = GetPagedRecordCount(EpisodesWithoutFilesBuilder(currentTime, startingSeasonNumber, seriesTags).SelectCountDistinct<Game>(x => x.Id), pagingSpec);

            return pagingSpec;
        }

        public PagingSpec<Game> EpisodesWhereCutoffUnmet(PagingSpec<Game> pagingSpec, List<QualitiesBelowCutoff> qualitiesBelowCutoff, bool includeSpecials, HashSet<int> seriesTags = null, List<int> quality = null)
        {
            var startingSeasonNumber = includeSpecials ? 0 : 1;
            var sortingByQuality = string.Equals(pagingSpec.SortKey, "quality", StringComparison.OrdinalIgnoreCase);
            var customSortExpression = sortingByQuality ? "MAX(COALESCE(\"r\".\"Score\", -1))" : null;

            pagingSpec.Records = GetPagedRecords(EpisodesWhereCutoffUnmetBuilder(qualitiesBelowCutoff, startingSeasonNumber, seriesTags, quality, sortingByQuality), pagingSpec, PagedQuery, customSortExpression);

            var countTemplate = $"SELECT COUNT(*) FROM (SELECT /**select**/ FROM \"{TableMapping.Mapper.TableNameMapping(typeof(Game))}\" /**join**/ /**innerjoin**/ /**leftjoin**/ /**where**/ /**groupby**/ /**having**/) AS \"Inner\"";
            pagingSpec.TotalRecords = GetPagedRecordCount(EpisodesWhereCutoffUnmetBuilder(qualitiesBelowCutoff, startingSeasonNumber, seriesTags, quality, sortingByQuality).Select(typeof(Game)), pagingSpec, countTemplate);

            return pagingSpec;
        }

        public List<Game> FindEpisodesBySceneNumbering(int platformId, int regionNumber, int gameNumber)
        {
            return new List<Game>();
        }

        public List<Game> FindEpisodesBySceneNumbering(int platformId, int sceneAbsoluteEpisodeNumber)
        {
            return new List<Game>();
        }

        public List<Game> EpisodesBetweenDates(DateTime startDate, DateTime endDate, bool includeUnmonitored, bool includeSpecials)
        {
            var builder = Builder().Where<Game>(rg => rg.ReleaseDateUtc >= startDate && rg.ReleaseDateUtc <= endDate);

            if (!includeSpecials)
            {
                builder = builder.Where<Game>(e => e.RegionNumber != 0);
            }

            if (!includeUnmonitored)
            {
                builder = builder.Where<Game>(e => e.Monitored == true)
                    .Join<Game, Platform>((l, r) => l.PlatformId == r.Id)
                    .Where<Platform>(e => e.Monitored == true);
            }

            return Query(builder);
        }

        public void SetMonitoredFlat(Game episode, bool monitored)
        {
            episode.Monitored = monitored;
            SetFields(episode, p => p.Monitored);

            ModelUpdated(episode, true);
        }

        public void SetMonitoredBySeason(int platformId, int regionNumber, bool monitored)
        {
            using (var conn = _database.OpenConnection())
            {
                conn.Execute("UPDATE \"Games\" SET \"Monitored\" = @monitored WHERE \"PlatformId\" = @platformId AND \"RegionNumber\" = @regionNumber AND \"Monitored\" != @monitored",
                    new { platformId = platformId, regionNumber = regionNumber, monitored = monitored });
            }
        }

        public void SetMonitored(IEnumerable<int> ids, bool monitored)
        {
            var episodes = ids.Select(x => new Game { Id = x, Monitored = monitored }).ToList();
            SetFields(episodes, p => p.Monitored);
        }

        public List<int> SetMonitored(int platformId, MonitorTypes monitor, int firstSeason, int lastSeason)
        {
            var parameters = new DynamicParameters();
            parameters.Add("platformId", platformId);

            using var conn = _database.OpenConnection();

            if (monitor == MonitorTypes.None)
            {
                SetMonitoredWhere(conn, null, "\"PlatformId\" = @platformId", false, parameters);

                return new List<int>();
            }

            string predicate;

            if (monitor == MonitorTypes.All)
            {
                predicate = "\"RegionNumber\" >= 0";
            }
            else if (monitor == MonitorTypes.DefaultRegion)
            {
                predicate = "\"RegionNumber\" = @firstSeason";
                parameters.Add("firstSeason", firstSeason);
            }
            else if (monitor == MonitorTypes.AllRetail)
            {
                predicate = "\"RegionNumber\" IN (1, 2, 3, 4)";
            }
            else if (monitor == MonitorTypes.NonRetail)
            {
                predicate = "\"RegionNumber\" IN (0, 5, 6, 7, 8, 9)";
            }
            else if (monitor == MonitorTypes.Missing)
            {
                predicate = "\"RegionNumber\" >= 0 AND \"RegionNumber\" <> 99 AND \"RomFileId\" = 0";
            }
            else
            {
                return GetSeasonNumbersWithMonitoredEpisodes(conn, platformId);
            }

            using (var tran = conn.BeginTransaction(IsolationLevel.ReadCommitted))
            {
                SetMonitoredWhere(conn, tran, $"\"PlatformId\" = @platformId AND ({predicate})", true, parameters);
                SetMonitoredWhere(conn, tran, $"\"PlatformId\" = @platformId AND NOT ({predicate})", false, parameters);
                tran.Commit();
            }

            return GetSeasonNumbersWithMonitoredEpisodes(conn, platformId);
        }

        public void SetFileId(Game episode, int fileId)
        {
            episode.RomFileId = fileId;

            SetFields(episode, ep => ep.RomFileId);

            ModelUpdated(episode, true);
        }

        public void ClearFileId(Game episode, bool unmonitor)
        {
            episode.RomFileId = 0;
            episode.Monitored &= !unmonitor;

            SetFields(episode, ep => ep.RomFileId, ep => ep.Monitored);

            ModelUpdated(episode, true);
        }

        private SqlBuilder EpisodesWithoutFilesBuilder(DateTime currentTime, int startingSeasonNumber, HashSet<int> seriesTags)
        {
            var builder = Builder()
                .Join<Game, Platform>((l, r) => l.PlatformId == r.Id)
                .Where<Game>(f => f.RomFileId == 0)
                .Where<Game>(f => f.RegionNumber >= startingSeasonNumber)
                .Where(BuildReleaseDateUtcCutoffWhereClause(currentTime));

            if (seriesTags is { Count: > 0 })
            {
                builder = builder.Where(BuildSeriesTagsWhereClause(seriesTags));
            }

            return builder;
        }

        private string BuildReleaseDateUtcCutoffWhereClause(DateTime currentTime)
        {
            return string.Format("\"Games\".\"ReleaseDateUtc\" <= '{0}'",
                                 currentTime.ToString("yyyy-MM-dd HH:mm:ss"));
        }

        private SqlBuilder EpisodesWhereCutoffUnmetBuilder(List<QualitiesBelowCutoff> qualitiesBelowCutoff, int startingSeasonNumber, HashSet<int> seriesTags, List<int> qualities, bool joinQualityRanks)
        {
            var builder = Builder()
                .Join<Game, Platform>((e, s) => e.PlatformId == s.Id)
                .LeftJoin<Game, RomFile>((e, ef) => e.RomFileId == ef.Id)
                .Where<Game>(e => e.RomFileId != 0)
                .Where<Game>(e => e.RegionNumber >= startingSeasonNumber)
                .Where(
                    string.Format("({0})",
                        BuildQualityCutoffWhereClause(qualitiesBelowCutoff)));

            if (seriesTags is { Count: > 0 })
            {
                builder = builder.Where(BuildSeriesTagsWhereClause(seriesTags));
            }

            if (qualities is { Count: > 0 })
            {
                builder = builder.Where(BuildQualityFilterWhereClause(qualities));
            }

            builder = builder
                .GroupBy<Game>(e => e.Id)
                .GroupBy<Platform>(s => s.Id);

            if (joinQualityRanks)
            {
                var qualityIdExpr = _database.DatabaseType == DatabaseType.PostgreSQL
                    ? "(\"RomFiles\".\"Quality\"::jsonb ->> 'quality')::int"
                    : "json_extract(\"RomFiles\".\"Quality\", '$.quality')";

                builder.LeftJoin(
                    $"\"QualityProfileQualityRanks\" AS \"r\" " +
                    $"ON \"r\".\"ProfileId\" = \"Platforms\".\"QualityProfileId\" " +
                    $"AND \"r\".\"QualityId\" = {qualityIdExpr}");
            }

            return builder;
        }

        private string BuildQualityCutoffWhereClause(List<QualitiesBelowCutoff> qualitiesBelowCutoff)
        {
            var qualityColumn = GetQualityColumnExpression();
            var clauses = new List<string>();

            foreach (var profile in qualitiesBelowCutoff)
            {
                foreach (var belowCutoff in profile.QualityIds)
                {
                    clauses.Add(string.Format(
                        "(\"Platforms\".\"QualityProfileId\" = {0} AND ({1} LIKE '%_quality_: {2},%' OR {1} LIKE '%_quality_:{2},%'))",
                        profile.ProfileId,
                        qualityColumn,
                        belowCutoff));
                }
            }

            return string.Format("({0})", string.Join(" OR ", clauses));
        }

        private string BuildSeriesTagsWhereClause(HashSet<int> tagIds)
        {
            var ids = string.Join(",", tagIds);

            if (_database.DatabaseType == DatabaseType.PostgreSQL)
            {
                return string.Format(
                    "EXISTS (SELECT 1 FROM jsonb_array_elements_text(\"Platforms\".\"Tags\"::jsonb) AS elem WHERE elem::int IN ({0}))",
                    ids);
            }

            return string.Format(
                "EXISTS (SELECT 1 FROM json_each(\"Platforms\".\"Tags\") WHERE json_each.value IN ({0}))",
                ids);
        }

        private string BuildQualityFilterWhereClause(List<int> qualityIds)
        {
            var qualityColumn = GetQualityColumnExpression();
            var clauses = qualityIds
                .Select(id => string.Format("({0} LIKE '%_quality_: {1},%' OR {0} LIKE '%_quality_:{1},%')", qualityColumn, id))
                .ToList();

            return string.Format("({0})", string.Join(" OR ", clauses));
        }

        private string GetQualityColumnExpression()
        {
            return _database.DatabaseType == DatabaseType.PostgreSQL
                ? "CAST(\"RomFiles\".\"Quality\" AS text)"
                : "\"RomFiles\".\"Quality\"";
        }

        private List<int> GetSeasonNumbersWithMonitoredEpisodes(IDbConnection conn, int platformId)
        {
            return conn.Query<int>("SELECT DISTINCT \"RegionNumber\" FROM \"Games\" WHERE \"PlatformId\" = @platformId AND \"Monitored\" = @monitored",
                new { platformId, monitored = true }).ToList();
        }

        private void SetMonitoredWhere(IDbConnection conn, IDbTransaction tran, string whereClause, bool monitored, DynamicParameters parameters)
        {
            var p = new DynamicParameters(parameters);
            p.Add("monitored", monitored);

            conn.Execute($"UPDATE \"Games\" SET \"Monitored\" = @monitored WHERE {whereClause} AND \"Monitored\" <> @monitored", p, tran);
        }

        private Game FindOneByReleaseDate(int platformId, string date)
        {
            var episodes = Query(s => s.PlatformId == platformId && s.ReleaseDate == date).ToList();

            if (!episodes.Any())
            {
                return null;
            }

            if (episodes.Count == 1)
            {
                return episodes.First();
            }

            _logger.Debug("Multiple games with the same release date were found, will exclude special regions");

            var regularEpisodes = episodes.Where(e => e.RegionNumber > 0).ToList();

            if (regularEpisodes.Count == 1)
            {
                _logger.Debug("Left with one game after excluding special regions");
                return regularEpisodes.First();
            }

            throw new InvalidOperationException("Multiple games with the same release date found");
        }
    }

    public class EpisodeRepository : GameRepository
    {
        public EpisodeRepository(IMainDatabase database, IEventAggregator eventAggregator, Logger logger)
            : base(database, eventAggregator, logger)
        {
        }
    }
}
