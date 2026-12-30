using System;
using System.Collections.Generic;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.Messaging.Commands;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Messaging.Commands
{
    [TestFixture]
    public class CommandQueueConcurrencyFixture
    {
        private CommandQueue _queue;
        private int _nextId;

        [SetUp]
        public void SetUp()
        {
            _queue = new CommandQueue();
            _nextId = 1;
        }

        private CommandModel QueueCommand(Command body)
        {
            var model = new CommandModel
            {
                Id = _nextId++,
                Name = body.Name,
                Body = body,
                Priority = CommandPriority.Normal,
                Status = CommandStatus.Queued,
                QueuedAt = DateTime.UtcNow
            };

            _queue.Add(model);
            return model;
        }

        [Test]
        public void should_allow_disk_commands_for_different_platforms_to_run_concurrently()
        {
            var first = QueueCommand(new RenameFilesCommand(1, new List<int> { 10 }));
            var second = QueueCommand(new RenameFilesCommand(2, new List<int> { 20 }));

            _queue.TryGet(out var dequeuedFirst).Should().BeTrue();
            dequeuedFirst.Id.Should().Be(first.Id);

            _queue.TryGet(out var dequeuedSecond).Should().BeTrue();
            dequeuedSecond.Id.Should().Be(second.Id);
        }

        [Test]
        public void should_serialize_disk_commands_for_same_platform()
        {
            var first = QueueCommand(new RenameFilesCommand(1, new List<int> { 10 }));
            QueueCommand(new RenameFilesCommand(1, new List<int> { 11 }));

            _queue.TryGet(out var dequeuedFirst).Should().BeTrue();
            dequeuedFirst.Id.Should().Be(first.Id);

            _queue.TryGet(out var dequeuedSecond).Should().BeFalse();
            dequeuedSecond.Should().BeNull();
        }

        [Test]
        public void should_serialize_global_disk_commands_with_platform_scoped_disk_commands()
        {
            var first = QueueCommand(new DownloadedGamesScanCommand());
            QueueCommand(new RenameFilesCommand(1, new List<int> { 10 }));

            _queue.TryGet(out var dequeuedFirst).Should().BeTrue();
            dequeuedFirst.Id.Should().Be(first.Id);

            _queue.TryGet(out var dequeuedSecond).Should().BeFalse();
            dequeuedSecond.Should().BeNull();
        }

        [Test]
        public void should_allow_process_monitored_downloads_while_rename_files_is_running()
        {
            var first = QueueCommand(new RenameFilesCommand(1, new List<int> { 10 }));
            var second = QueueCommand(new ProcessMonitoredDownloadsCommand());

            _queue.TryGet(out var dequeuedFirst).Should().BeTrue();
            dequeuedFirst.Id.Should().Be(first.Id);

            _queue.TryGet(out var dequeuedSecond).Should().BeTrue();
            dequeuedSecond.Id.Should().Be(second.Id);
        }

        [Test]
        public void should_allow_process_monitored_downloads_while_rename_platform_is_running()
        {
            var first = QueueCommand(new RenamePlatformCommand { PlatformIds = new List<int> { 1, 2 } });
            var second = QueueCommand(new ProcessMonitoredDownloadsCommand());

            _queue.TryGet(out var dequeuedFirst).Should().BeTrue();
            dequeuedFirst.Id.Should().Be(first.Id);

            _queue.TryGet(out var dequeuedSecond).Should().BeTrue();
            dequeuedSecond.Id.Should().Be(second.Id);
        }

        [Test]
        public void should_allow_rename_while_process_monitored_downloads_is_running()
        {
            var first = QueueCommand(new ProcessMonitoredDownloadsCommand());
            var second = QueueCommand(new RenameFilesCommand(1, new List<int> { 10 }));

            _queue.TryGet(out var dequeuedFirst).Should().BeTrue();
            dequeuedFirst.Id.Should().Be(first.Id);

            _queue.TryGet(out var dequeuedSecond).Should().BeTrue();
            dequeuedSecond.Id.Should().Be(second.Id);
        }
    }
}
