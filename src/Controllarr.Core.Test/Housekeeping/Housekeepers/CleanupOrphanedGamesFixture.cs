using Controllarr.Core.Housekeeping.Housekeepers;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Housekeeping.Housekeepers
{
    [TestFixture]
    public class CleanupOrphanedGamesFixture : DbTest<CleanupOrphanedGames, Game>
    {
        [Test]
        public void should_delete_orphaned_episodes()
        {
            var episode = Builder<Game>.CreateNew()
                                          .BuildNew();

            Db.Insert(episode);
            Subject.Clean();
            AllStoredModels.Should().BeEmpty();
        }

        [Test]
        public void should_not_delete_unorphaned_episodes()
        {
            var series = Builder<Platform>.CreateNew()
                                        .BuildNew();

            Db.Insert(series);

            var episodes = Builder<Game>.CreateListOfSize(2)
                                          .TheFirst(1)
                                          .With(e => e.PlatformId = series.Id)
                                          .BuildListOfNew();

            Db.InsertMany(episodes);
            Subject.Clean();
            AllStoredModels.Should().HaveCount(1);
            AllStoredModels.Should().Contain(e => e.PlatformId == series.Id);
        }
    }
}
