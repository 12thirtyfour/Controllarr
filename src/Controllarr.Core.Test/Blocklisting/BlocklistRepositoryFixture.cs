using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Blocklisting;
using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Blocklisting
{
    [TestFixture]
    public class BlocklistRepositoryFixture : DbTest<BlocklistRepository, Blocklist>
    {
        private Blocklist _blocklist;
        private Platform _series1;
        private Platform _series2;

        [SetUp]
        public void Setup()
        {
            _blocklist = new Blocklist
                     {
                         PlatformId = 12345,
                         GameIds = new List<int> { 1 },
                         Quality = new QualityModel(Quality.NoIntroVerified),
                         Languages = new List<Language> { Language.English },
                         SourceTitle = "series.title.s01e01",
                         Date = DateTime.UtcNow
                     };

            _series1 = Builder<Platform>.CreateNew()
                                      .With(s => s.Id = 7)
                                      .Build();

            _series2 = Builder<Platform>.CreateNew()
                                      .With(s => s.Id = 8)
                                      .Build();
        }

        [Test]
        public void should_be_able_to_write_to_database()
        {
            Subject.Insert(_blocklist);
            Subject.All().Should().HaveCount(1);
        }

        [Test]
        public void should_should_have_episode_ids()
        {
            Subject.Insert(_blocklist);

            Subject.All().First().GameIds.Should().Contain(_blocklist.GameIds);
        }

        [Test]
        public void should_check_for_blocklisted_title_case_insensative()
        {
            Subject.Insert(_blocklist);

            Subject.BlocklistedByTitle(_blocklist.PlatformId, _blocklist.SourceTitle.ToUpperInvariant()).Should().HaveCount(1);
        }

        [Test]
        public void should_delete_blocklists_by_seriesId()
        {
            var blocklistItems = Builder<Blocklist>.CreateListOfSize(5)
                .TheFirst(1)
                .With(c => c.PlatformId = _series2.Id)
                .TheRest()
                .With(c => c.PlatformId = _series1.Id)
                .All()
                .With(c => c.Quality = new QualityModel())
                .With(c => c.Languages = new List<Language>())
                .With(c => c.GameIds = new List<int> { 1 })
                .BuildListOfNew();

            Db.InsertMany(blocklistItems);

            Subject.DeleteForSeriesIds(new List<int> { _series1.Id });

            var removedSeriesBlocklists = Subject.BlocklistedBySeries(_series1.Id);
            var nonRemovedSeriesBlocklists = Subject.BlocklistedBySeries(_series2.Id);

            removedSeriesBlocklists.Should().HaveCount(0);
            nonRemovedSeriesBlocklists.Should().HaveCount(1);
        }
    }
}
