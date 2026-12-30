using Controllarr.Core.Datastore;
using Controllarr.Core.Housekeeping.Housekeepers;
using Controllarr.Core.Test.Framework;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Housekeeping.Housekeepers
{
    [TestFixture]
    public class OptimizeSqliteDatabaseFixture : CoreTest<OptimizeSqliteDatabase>
    {
        [Test]
        public void should_not_open_connection_when_database_is_postgresql()
        {
            Mocker.GetMock<IMainDatabase>()
                .SetupGet(x => x.DatabaseType)
                .Returns(DatabaseType.PostgreSQL);

            Subject.Clean();

            Mocker.GetMock<IMainDatabase>()
                .Verify(x => x.OpenConnection(), Times.Never());
        }
    }
}
