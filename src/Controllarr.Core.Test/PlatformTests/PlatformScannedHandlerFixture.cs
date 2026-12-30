using System.Collections.Generic;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests
{
    [TestFixture]
    public class PlatformScannedHandlerFixture : CoreTest<PlatformScannedHandler>
    {
        [Test]
        public void should_queue_search_before_publishing_series_add_completed()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.AddOptions = new AddPlatformOptions { SearchForMissingEpisodes = true })
                                        .Build();

            var calls = new List<string>();

            Mocker.GetMock<IManageCommandQueue>()
                  .Setup(s => s.Push(It.IsAny<MissingGameSearchCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()))
                  .Callback(() => calls.Add("search"));

            Mocker.GetMock<IEventAggregator>()
                  .Setup(s => s.PublishEvent(It.IsAny<PlatformAddCompletedEvent>()))
                  .Callback(() => calls.Add("addCompleted"));

            Subject.Handle(new PlatformScannedEvent(series, new List<string>()));

            calls.Should().Equal("search", "addCompleted");

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(s => s.Push(It.Is<MissingGameSearchCommand>(c => c.SearchCollectionFirst), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }

        [Test]
        public void should_not_queue_search_when_monitor_is_none()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.AddOptions = new AddPlatformOptions
                                        {
                                            Monitor = MonitorTypes.None,
                                            SearchForMissingEpisodes = true,
                                            SearchForCutoffUnmetEpisodes = true
                                        })
                                        .Build();

            Subject.Handle(new PlatformScannedEvent(series, new List<string>()));

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(s => s.Push(It.IsAny<PlatformSearchCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(s => s.Push(It.IsAny<MissingGameSearchCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(s => s.PublishEvent(It.IsAny<PlatformAddCompletedEvent>()), Times.Once());
        }
    }
}
