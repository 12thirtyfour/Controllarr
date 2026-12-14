using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat.Commands;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Platforms.Commands;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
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

            Mocker.GetMock<IImportListFactory>()
                .Setup(f => f.AutomaticAddEnabled(false))
                .Returns(new List<IImportList>());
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
        public void should_disable_import_list_sync_when_no_lists_enabled_and_keep_rss_sync_enabled()
        {
            Subject.Handle(new ApplicationStartedEvent());

            var scheduledTasks = Subject.GetAll();
            scheduledTasks.Single(t => t.TypeName == typeof(ImportListSyncCommand).FullName).Interval.Should().Be(0);
            scheduledTasks.Single(t => t.TypeName == typeof(RssSyncCommand).FullName).Interval.Should().Be(15);
        }

        [Test]
        public void should_enable_hourly_import_list_sync_when_automatic_list_configured()
        {
            Mocker.GetMock<IImportListFactory>()
                .Setup(f => f.AutomaticAddEnabled(false))
                .Returns(new List<IImportList> { new Mock<IImportList>().Object });

            Subject.Handle(new ApplicationStartedEvent());

            var scheduledTasks = Subject.GetAll();
            scheduledTasks.Single(t => t.TypeName == typeof(ImportListSyncCommand).FullName).Interval.Should().Be(60);
        }
    }
}
