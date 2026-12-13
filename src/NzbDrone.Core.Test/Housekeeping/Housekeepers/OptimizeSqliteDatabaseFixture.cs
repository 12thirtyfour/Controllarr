using Moq;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Housekeeping.Housekeepers;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Housekeeping.Housekeepers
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
