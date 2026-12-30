using System;
using Controllarr.Core.Datastore;
using Dapper;
using NLog;

namespace Controllarr.Core.Housekeeping.Housekeepers
{
    public class OptimizeSqliteDatabase : IHousekeepingTask
    {
        private readonly IMainDatabase _database;
        private readonly Logger _logger;

        public OptimizeSqliteDatabase(IMainDatabase database, Logger logger)
        {
            _database = database;
            _logger = logger;
        }

        public void Clean()
        {
            if (_database.DatabaseType != DatabaseType.SQLite)
            {
                return;
            }

            try
            {
                using var connection = _database.OpenConnection();
                connection.Execute("PRAGMA optimize;");
                connection.Execute("PRAGMA wal_checkpoint(TRUNCATE);");
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to run SQLite PRAGMA optimize / WAL checkpoint during housekeeping");
            }
        }
    }
}
