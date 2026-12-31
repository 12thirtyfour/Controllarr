using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Cache;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat.Commands;
using Controllarr.Core.Indexers;
using Controllarr.Core.Jobs;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.MetadataSource.Game.Commands;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.JobTests
{
    [TestFixture]
    public class TaskManagerFixture : CoreTest<TaskManager>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());

            Mocker.GetMock<IConfigService>()
                .SetupGet(c => c.BackupInterval)
                .Returns(7);

            Mocker.GetMock<IConfigService>()
                .SetupGet(c => c.RssSyncInterval)
                .Returns(15);

            Mocker.GetMock<IScheduledTaskRepository>()
                .Setup(r => r.All())
                .Returns(new List<ScheduledTask>());
        }

        [Test]
        public void should_not_schedule_automatic_library_refresh_on_startup()
        {
            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IScheduledTaskRepository>()
                .Verify(r => r.Upsert(It.Is<ScheduledTask>(t => t.TypeName == typeof(RefreshPlatformCommand).FullName)), Times.Never());

            var scheduledTasks = Subject.GetAll();
            scheduledTasks.Should().NotContain(t => t.TypeName == typeof(RefreshPlatformCommand).FullName);
            scheduledTasks.Should().Contain(t => t.TypeName == typeof(UpdateDatCatalogsCommand).FullName);
        }

        [Test]
        public void should_remove_legacy_scheduled_refresh_platform_task_on_startup()
        {
            Mocker.GetMock<IScheduledTaskRepository>()
                .Setup(r => r.All())
                .Returns(new List<ScheduledTask>
                {
                    new ScheduledTask
                    {
                        Id = 42,
                        TypeName = typeof(RefreshPlatformCommand).FullName,
                        Interval = 12 * 60
                    }
                });

            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IScheduledTaskRepository>()
                .Verify(r => r.Delete(42), Times.Once());
        }

        [Test]
        public void should_keep_rss_sync_enabled_on_startup()
        {
            Subject.Handle(new ApplicationStartedEvent());

            var scheduledTasks = Subject.GetAll();
            scheduledTasks.Single(t => t.TypeName == typeof(RssSyncCommand).FullName).Interval.Should().Be(15);
            scheduledTasks.Single(t => t.TypeName == typeof(SyncMissingMediaAssetsCommand).FullName).Interval.Should().Be(24 * 60);
        }
    }
}
