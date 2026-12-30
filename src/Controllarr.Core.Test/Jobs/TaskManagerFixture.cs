using System;
using System.Collections.Generic;
using Controllarr.Common.Cache;
using Controllarr.Core.Indexers;
using Controllarr.Core.Jobs;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Jobs
{
    [TestFixture]
    public class TaskManagerFixture : CoreTest<TaskManager>
    {
        [Test]
        public void should_not_throw_when_command_executed_before_cache_populated()
        {
            var scheduledTask = new ScheduledTask
            {
                Id = 1,
                TypeName = typeof(RssSyncCommand).FullName,
                Interval = 0
            };

            Mocker.GetMock<IScheduledTaskRepository>()
                .Setup(r => r.All())
                .Returns(new List<ScheduledTask> { scheduledTask });

            var cacheMock = new Mock<ICached<ScheduledTask>>();
            cacheMock.Setup(c => c.Find(It.IsAny<string>())).Returns((ScheduledTask)null);

            Mocker.GetMock<ICacheManager>()
                .Setup(m => m.GetCache<ScheduledTask>(typeof(TaskManager)))
                .Returns(cacheMock.Object);

            var command = new CommandModel
            {
                Body = new RssSyncCommand(),
                StartedAt = DateTime.UtcNow
            };

            Action act = () => Subject.Handle(new CommandExecutedEvent(command));

            act.Should().NotThrow();
            Mocker.GetMock<IScheduledTaskRepository>()
                .Verify(r => r.SetLastExecutionTime(1, It.IsAny<DateTime>(), It.IsAny<DateTime>()), Times.Once);
        }
    }
}
