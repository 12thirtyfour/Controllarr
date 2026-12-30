using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Datastore;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests.GameServiceTests
{
    [TestFixture]
    public class HandleRomFileDeletedFixture : CoreTest<GameService>
    {
        private Platform _series;
        private RomFile _episodeFile;
        private List<Game> _episodes;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>
                .CreateNew()
                .Build();

            _episodeFile = Builder<RomFile>
                .CreateNew()
                .With(e => e.PlatformId = _series.Id)
                .Build();
        }

        private void GivenSingleEpisodeFile()
        {
            _episodes = Builder<Game>
                .CreateListOfSize(1)
                .All()
                .With(e => e.PlatformId = _series.Id)
                .With(e => e.Monitored = true)
                .Build()
                .ToList();

            Mocker.GetMock<IEpisodeRepository>()
                  .Setup(s => s.GetEpisodeByFileId(_episodeFile.Id))
                  .Returns(_episodes);
        }

        private void GivenMultiEpisodeFile()
        {
            _episodes = Builder<Game>
                .CreateListOfSize(2)
                .All()
                .With(e => e.PlatformId = _series.Id)
                .With(e => e.Monitored = true)
                .Build()
                .ToList();

            Mocker.GetMock<IEpisodeRepository>()
                  .Setup(s => s.GetEpisodeByFileId(_episodeFile.Id))
                  .Returns(_episodes);
        }

        [Test]
        public void should_set_EpisodeFileId_to_zero()
        {
            GivenSingleEpisodeFile();

            Subject.Handle(new RomFileDeletedEvent(_episodeFile, DeleteMediaFileReason.MissingFromDisk));

            Mocker.GetMock<IEpisodeRepository>()
                .Verify(v => v.ClearFileId(It.IsAny<Game>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_update_each_episode_for_file()
        {
            GivenMultiEpisodeFile();

            Subject.Handle(new RomFileDeletedEvent(_episodeFile, DeleteMediaFileReason.MissingFromDisk));

            Mocker.GetMock<IEpisodeRepository>()
                .Verify(v => v.ClearFileId(It.IsAny<Game>(), It.IsAny<bool>()), Times.Exactly(2));
        }

        [Test]
        public void should_set_monitored_to_false_if_autoUnmonitor_is_true_and_is_not_for_an_upgrade()
        {
            GivenSingleEpisodeFile();

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.AutoUnmonitorPreviouslyDownloadedGames)
                  .Returns(true);

            Subject.Handle(new RomFileDeletedEvent(_episodeFile, DeleteMediaFileReason.MissingFromDisk));
            Subject.HandleAsync(new PlatformScannedEvent(_series, new List<string>()));

            Mocker.GetMock<IEpisodeRepository>()
                .Verify(v => v.SetMonitored(It.IsAny<IEnumerable<int>>(), false), Times.Once());
        }

        [Test]
        public void should_leave_monitored_if_autoUnmonitor_is_true_and_missing_episode_is_replaced()
        {
            GivenSingleEpisodeFile();

            var newEpisodeFile = _episodeFile.JsonClone();
            newEpisodeFile.Id = 123;
            newEpisodeFile.Games = new LazyLoaded<List<Game>>(_episodes);

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.AutoUnmonitorPreviouslyDownloadedGames)
                .Returns(true);

            Subject.Handle(new RomFileDeletedEvent(_episodeFile, DeleteMediaFileReason.MissingFromDisk));
            Subject.Handle(new RomFileAddedEvent(newEpisodeFile));
            Subject.HandleAsync(new PlatformScannedEvent(_series, new List<string>()));

            Mocker.GetMock<IEpisodeRepository>()
                .Verify(v => v.SetMonitored(It.IsAny<IEnumerable<int>>(), false), Times.Never());
        }

        [Test]
        public void should_leave_monitored_to_true_if_autoUnmonitor_is_false()
        {
            GivenSingleEpisodeFile();

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.AutoUnmonitorPreviouslyDownloadedGames)
                  .Returns(false);

            Subject.Handle(new RomFileDeletedEvent(_episodeFile, DeleteMediaFileReason.Upgrade));

            Mocker.GetMock<IEpisodeRepository>()
                .Verify(v => v.ClearFileId(It.IsAny<Game>(), false), Times.Once());
        }

        [Test]
        public void should_leave_monitored_to_true_if_autoUnmonitor_is_true_and_is_for_an_upgrade()
        {
            GivenSingleEpisodeFile();

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.AutoUnmonitorPreviouslyDownloadedGames)
                  .Returns(true);

            Subject.Handle(new RomFileDeletedEvent(_episodeFile, DeleteMediaFileReason.Upgrade));

            Mocker.GetMock<IEpisodeRepository>()
                .Verify(v => v.ClearFileId(It.IsAny<Game>(), false), Times.Once());
        }

        [Test]
        public void should_leave_monitored_to_true_if_autoUnmonitor_is_true_and_is_for_manual_override()
        {
            GivenSingleEpisodeFile();

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.AutoUnmonitorPreviouslyDownloadedGames)
                  .Returns(true);

            Subject.Handle(new RomFileDeletedEvent(_episodeFile, DeleteMediaFileReason.ManualOverride));

            Mocker.GetMock<IEpisodeRepository>()
                  .Verify(v => v.ClearFileId(It.IsAny<Game>(), false), Times.Once());
        }
    }
}
