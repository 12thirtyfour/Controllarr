using System.Linq;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests.GameRepositoryTests
{
    [TestFixture]
    public class FindGameFixture : DbTest<EpisodeRepository, Game>
    {
        private Game _episode1;
        private Game _episode2;

        [SetUp]
        public void Setup()
        {
            _episode1 = Builder<Game>.CreateNew()
                                       .With(e => e.PlatformId = 1)
                                       .With(e => e.RegionNumber = 1)
                                       .With(e => e.GameNumber = 3)
                                       .With(e => e.AbsoluteGameNumber = 3)
                                       .BuildNew();

            _episode2 = Builder<Game>.CreateNew()
                                        .With(e => e.PlatformId = 1)
                                        .With(e => e.RegionNumber = 1)
                                        .With(e => e.GameNumber = 4)
                                        .BuildNew();

            _episode1 = Db.Insert(_episode1);
        }

        [Test]
        public void should_find_episode_by_standard_numbering()
        {
            Subject.Find(_episode1.PlatformId, _episode1.RegionNumber, _episode1.GameNumber)
                   .Id
                   .Should()
                   .Be(_episode1.Id);
        }

        [Test]
        public void should_not_find_episode_that_does_not_exist()
        {
            Subject.Find(_episode1.PlatformId, _episode1.RegionNumber + 1, _episode1.GameNumber)
                   .Should()
                   .BeNull();
        }

        [Test]
        public void should_find_episode_by_absolute_numbering()
        {
            Subject.Find(_episode1.PlatformId, _episode1.AbsoluteGameNumber.Value)
                .Id
                .Should()
                .Be(_episode1.Id);
        }
    }
}
