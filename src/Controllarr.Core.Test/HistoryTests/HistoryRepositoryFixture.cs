using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.History;
using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.HistoryTests
{
    [TestFixture]
    public class HistoryRepositoryFixture : DbTest<HistoryRepository, GameHistory>
    {
        private Platform _series1;
        private Platform _series2;

        [SetUp]
        public void Setup()
        {
            _series1 = Builder<Platform>.CreateNew()
                                      .With(s => s.Id = 7)
                                      .Build();

            _series2 = Builder<Platform>.CreateNew()
                                      .With(s => s.Id = 8)
                                      .Build();
        }

        [Test]
        public void should_read_write_dictionary()
        {
            var history = Builder<GameHistory>.CreateNew()
                .With(c => c.Languages = new List<Language> { Language.English })
                .With(c => c.Quality = new QualityModel())
                .BuildNew();

            history.Data.Add("key1", "value1");
            history.Data.Add("key2", "value2");

            Subject.Insert(history);

            StoredModel.Data.Should().HaveCount(2);
        }

        [Test]
        public void should_get_download_history()
        {
            var historyBluray = Builder<GameHistory>.CreateNew()
                .With(c => c.Languages = new List<Language> { Language.English })
                .With(c => c.Quality = new QualityModel(Quality.NoIntroVerified))
                .With(c => c.PlatformId = 12)
                .With(c => c.EventType = GameHistoryEventType.Grabbed)
                .BuildNew();

            var historyDvd = Builder<GameHistory>.CreateNew()
                .With(c => c.Languages = new List<Language> { Language.English })
                .With(c => c.Quality = new QualityModel(Quality.TranslationPatch))
                .With(c => c.PlatformId = 12)
                .With(c => c.EventType = GameHistoryEventType.Grabbed)
             .BuildNew();

            Subject.Insert(historyBluray);
            Subject.Insert(historyDvd);

            var downloadHistory = Subject.FindDownloadHistory(12, new QualityModel(Quality.NoIntroVerified));

            downloadHistory.Should().HaveCount(1);
        }

        [Test]
        public void should_delete_history_items_by_seriesId()
        {
            var items = Builder<GameHistory>.CreateListOfSize(5)
                .TheFirst(1)
                .With(c => c.PlatformId = _series2.Id)
                .TheRest()
                .With(c => c.PlatformId = _series1.Id)
                .All()
                .With(c => c.Id = 0)
                .With(c => c.Quality = new QualityModel(Quality.NoIntroVerified))
                .With(c => c.Languages = new List<Language> { Language.English })
                .With(c => c.EventType = GameHistoryEventType.Grabbed)
                .BuildListOfNew();

            Db.InsertMany(items);

            Subject.DeleteForSeries(new List<int> { _series1.Id });

            var dbItems = Subject.All();
            var removedItems = dbItems.Where(h => h.PlatformId == _series1.Id);
            var nonRemovedItems = dbItems.Where(h => h.PlatformId == _series2.Id);

            removedItems.Should().HaveCount(0);
            nonRemovedItems.Should().HaveCount(1);
        }
    }
}
