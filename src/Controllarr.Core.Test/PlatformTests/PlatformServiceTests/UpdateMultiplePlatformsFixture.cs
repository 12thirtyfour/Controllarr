using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests.PlatformServiceTests
{
    [TestFixture]
    public class UpdateMultiplePlatformsFixture : CoreTest<PlatformService>
    {
        private List<Platform> _series;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateListOfSize(5)
                .All()
                .With(s => s.QualityProfileId = 1)
                .With(s => s.Monitored)
                .With(s => s.RegionFolder)
                .With(s => s.Path = @"C:\Test\name".AsOsAgnostic())
                .With(s => s.RootFolderPath = "")
                .With(s => s.PendingPath = null)
                .Build().ToList();

            Mocker.GetMock<IManageCommandQueue>()
                .Setup(s => s.All())
                .Returns(new List<CommandModel>());
        }

        private void GivenPendingMove(IEnumerable<int> platformIds)
        {
            Mocker.GetMock<IManageCommandQueue>()
                .Setup(s => s.All())
                .Returns(new List<CommandModel>
                {
                    new CommandModel
                    {
                        Status = CommandStatus.Queued,
                        Body = new BulkMovePlatformCommand
                        {
                            Series = platformIds.Select(id => new BulkMovePlatform { PlatformId = id }).ToList()
                        }
                    }
                });
        }

        [Test]
        public void should_call_repo_updateMany()
        {
            Subject.UpdateSeries(_series, true);

            Mocker.GetMock<ISeriesRepository>().Verify(v => v.UpdateMany(_series), Times.Once());
        }

        [Test]
        public void should_update_path_when_rootFolderPath_is_supplied()
        {
            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            _series.ForEach(s => s.RootFolderPath = newRoot);

            Mocker.GetMock<IBuildSeriesPaths>()
                  .Setup(s => s.BuildPath(It.IsAny<Platform>(), true))
                  .Returns<Platform, bool>((s, u) => Path.Combine(s.RootFolderPath, s.Title));

            Subject.UpdateSeries(_series, false).ForEach(s => s.Path.Should().StartWith(newRoot));
        }

        [Test]
        public void should_not_update_path_directly_when_deferring()
        {
            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            _series.ForEach(s => s.RootFolderPath = newRoot);

            Mocker.GetMock<IBuildSeriesPaths>()
                  .Setup(s => s.BuildPath(It.IsAny<Platform>(), false))
                  .Returns<Platform, bool>((s, u) => Path.Combine(s.RootFolderPath, s.Title));

            var originalPaths = _series.ToDictionary(s => s.Id, s => s.Path);

            var result = Subject.UpdateSeries(_series, true);

            result.Should().OnlyContain(s => s.Path == originalPaths[s.Id]);
        }

        [Test]
        public void should_not_update_path_when_deferred_and_rootFolderPath_is_empty()
        {
            var result = Subject.UpdateSeries(_series, true);

            result.ForEach(s =>
            {
                var expectedPath = _series.Single(ser => ser.Id == s.Id).Path;
                s.Path.Should().Be(expectedPath);
            });

            Mocker.GetMock<IBuildSeriesPaths>().Verify(v => v.BuildPath(It.IsAny<Platform>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_be_able_to_update_many_series()
        {
            var series = Builder<Platform>.CreateListOfSize(50)
                                        .All()
                                        .With(s => s.Path = (@"C:\Test\TV\" + s.Path).AsOsAgnostic())
                                        .Build()
                                        .ToList();

            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            series.ForEach(s => s.RootFolderPath = newRoot);

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetSeriesFolder(It.IsAny<Platform>(), (NamingConfig)null))
                  .Returns<Platform, NamingConfig>((s, n) => s.Title);

            Subject.UpdateSeries(series, false);
        }

        [Test]
        public void should_not_overwrite_pending_path_when_a_move_is_already_pending()
        {
            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            var existingPendingPath = @"C:\Test\TV3\name".AsOsAgnostic();

            _series.ForEach(s =>
            {
                s.RootFolderPath = newRoot;
                s.PendingPath = existingPendingPath;
            });

            GivenPendingMove(_series.Select(s => s.Id));

            var result = Subject.UpdateSeries(_series, true);

            ExceptionVerification.ExpectedWarns(_series.Count);

            result.Should().OnlyContain(s => s.PendingPath == existingPendingPath);
            Mocker.GetMock<IBuildSeriesPaths>().Verify(v => v.BuildPath(It.IsAny<Platform>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_set_pending_path_when_deferring()
        {
            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            _series.ForEach(s => s.RootFolderPath = newRoot);

            Mocker.GetMock<IBuildSeriesPaths>()
                  .Setup(s => s.BuildPath(It.IsAny<Platform>(), false))
                  .Returns<Platform, bool>((s, u) => Path.Combine(s.RootFolderPath, s.Title));

            var result = Subject.UpdateSeries(_series, true);

            result.Should().OnlyContain(s => s.PendingPath != null && s.PendingPath.StartsWith(newRoot));
        }

        [Test]
        public void should_push_bulk_move_command_when_deferring()
        {
            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            _series.ForEach(s => s.RootFolderPath = newRoot);

            Mocker.GetMock<IBuildSeriesPaths>()
                  .Setup(s => s.BuildPath(It.IsAny<Platform>(), false))
                  .Returns<Platform, bool>((s, u) => Path.Combine(s.RootFolderPath, s.Title));

            Subject.UpdateSeries(_series, true);

            Mocker.GetMock<IManageCommandQueue>()
                .Verify(v => v.Push(It.Is<BulkMovePlatformCommand>(c => c.Series.Select(m => m.PlatformId).ToList().SequenceEqual(_series.Select(s => s.Id).ToList())), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }

        [Test]
        public void should_not_push_bulk_move_command_when_a_move_is_already_pending()
        {
            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            _series.ForEach(s =>
            {
                s.RootFolderPath = newRoot;
                s.PendingPath = @"C:\Test\TV3\name".AsOsAgnostic();
            });

            GivenPendingMove(_series.Select(s => s.Id));

            Subject.UpdateSeries(_series, true);

            ExceptionVerification.ExpectedWarns(_series.Count);

            Mocker.GetMock<IManageCommandQueue>()
                .Verify(v => v.Push(It.IsAny<BulkMovePlatformCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }

        [Test]
        public void should_not_push_bulk_move_command_when_not_deferring()
        {
            var newRoot = @"C:\Test\TV2".AsOsAgnostic();
            _series.ForEach(s => s.RootFolderPath = newRoot);

            Mocker.GetMock<IBuildSeriesPaths>()
                  .Setup(s => s.BuildPath(It.IsAny<Platform>(), true))
                  .Returns<Platform, bool>((s, u) => Path.Combine(s.RootFolderPath, s.Title));

            Subject.UpdateSeries(_series, false);

            Mocker.GetMock<IManageCommandQueue>()
                .Verify(v => v.Push(It.IsAny<BulkMovePlatformCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }

        [Test]
        public void should_not_touch_path_or_pending_path_for_series_with_genuine_pending_move_when_not_moving_files()
        {
            var pendingPath = @"C:\Test\TV3\name".AsOsAgnostic();
            _series.ForEach(s => s.PendingPath = pendingPath);
            GivenPendingMove(_series.Select(s => s.Id));

            var originalPaths = _series.ToDictionary(s => s.Id, s => s.Path);

            var result = Subject.UpdateSeries(_series, false);

            result.Should().OnlyContain(s => s.Path == originalPaths[s.Id] && s.PendingPath == pendingPath);
        }
    }
}
