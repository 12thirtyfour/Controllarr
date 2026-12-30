using Controllarr.Core.Datastore;
using Dapper;

namespace Controllarr.Core.Housekeeping.Housekeepers
{
    public class CleanupOrphanedPendingReleases : IHousekeepingTask
    {
        private readonly IMainDatabase _database;

        public CleanupOrphanedPendingReleases(IMainDatabase database)
        {
            _database = database;
        }

        public void Clean()
        {
            using var mapper = _database.OpenConnection();
            mapper.Execute(@"DELETE FROM ""PendingReleases""
                                     WHERE ""Id"" IN (
                                     SELECT ""PendingReleases"".""Id"" FROM ""PendingReleases""
                                     LEFT OUTER JOIN ""Platforms""
                                     ON ""PendingReleases"".""PlatformId"" = ""Platforms"".""Id""
                                     WHERE ""Platforms"".""Id"" IS NULL)");
        }
    }
}
