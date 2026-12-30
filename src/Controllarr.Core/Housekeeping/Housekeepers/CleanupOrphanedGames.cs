using Controllarr.Core.Datastore;
using Dapper;

namespace Controllarr.Core.Housekeeping.Housekeepers
{
    public class CleanupOrphanedGames : IHousekeepingTask
    {
        private readonly IMainDatabase _database;

        public CleanupOrphanedGames(IMainDatabase database)
        {
            _database = database;
        }

        public void Clean()
        {
            using var mapper = _database.OpenConnection();
            mapper.Execute(@"DELETE FROM ""Games""
                                     WHERE ""Id"" IN (
                                     SELECT ""Games"".""Id"" FROM ""Games""
                                     LEFT OUTER JOIN ""Platforms""
                                     ON ""Games"".""PlatformId"" = ""Platforms"".""Id""
                                     WHERE ""Platforms"".""Id"" IS NULL)");
        }
    }
}
