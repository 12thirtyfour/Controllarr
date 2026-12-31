using System.Collections.Generic;
using Controllarr.Core.Configuration;
using Controllarr.Core.Datastore;
using Controllarr.Core.Download;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Download
{
    [TestFixture]
    public class RedownloadFailedDownloadServiceFixture : CoreTest<RedownloadFailedDownloadService>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.AutoRedownloadFailed)
                  .Returns(true);

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.AutoRedownloadFailedFromInteractiveSearch)
                  .Returns(true);
        }

        [Test]
        public void should_fallback_to_game_search_when_first_game_returns_null()
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisode(101))
                  .Returns((Game)null);

            Subject.Handle(new DownloadFailedEvent
            {
                PlatformId = 1,
                GameIds = new List<int> { 101, 102 },
                ReleaseSource = ReleaseSourceType.Rss
            });

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(q => q.Push(It.Is<GameSearchCommand>(c => c.GameIds.Count == 2), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once);
        }

        [Test]
        public void should_fallback_to_game_search_when_first_game_throws_model_not_found()
        {
            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisode(201))
                  .Throws(new ModelNotFoundException(typeof(Game), 201));

            Subject.Handle(new DownloadFailedEvent
            {
                PlatformId = 1,
                GameIds = new List<int> { 201, 202 },
                ReleaseSource = ReleaseSourceType.Rss
            });

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(q => q.Push(It.Is<GameSearchCommand>(c => c.GameIds.Count == 2), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once);
        }
    }
}
