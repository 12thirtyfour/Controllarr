using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Controllarr.Core.Dat;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.Platforms.Commands;

namespace Controllarr.Core.Messaging.Commands
{
    public class CommandQueue : IEnumerable
    {
        private readonly object _mutex = new object();
        private readonly List<CommandModel> _items;

        public CommandQueue()
        {
            _items = new List<CommandModel>();
        }

        public int Count => _items.Count;

        public void Add(CommandModel item)
        {
            lock (_mutex)
            {
                _items.Add(item);

                Monitor.PulseAll(_mutex);
            }
        }

        public IEnumerator<CommandModel> GetEnumerator()
        {
            List<CommandModel> copy = null;

            lock (_mutex)
            {
                copy = new List<CommandModel>(_items);
            }

            return copy.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public List<CommandModel> All()
        {
            List<CommandModel> rval = null;

            lock (_mutex)
            {
                rval = _items;
            }

            return rval;
        }

        public CommandModel Find(int id)
        {
            return All().FirstOrDefault(q => q.Id == id);
        }

        public void RemoveMany(IEnumerable<CommandModel> commands)
        {
            lock (_mutex)
            {
                foreach (var command in commands)
                {
                    _items.Remove(command);
                }

                Monitor.PulseAll(_mutex);
            }
        }

        public bool RemoveIfQueued(int id)
        {
            var rval = false;

            lock (_mutex)
            {
                var command = _items.FirstOrDefault(q => q.Id == id);

                if (command?.Status == CommandStatus.Queued)
                {
                    _items.Remove(command);
                    rval = true;

                    Monitor.PulseAll(_mutex);
                }
            }

            return rval;
        }

        public List<CommandModel> QueuedOrStarted()
        {
            return All().Where(q => q.Status == CommandStatus.Queued || q.Status == CommandStatus.Started)
                        .ToList();
        }

        public IEnumerable<CommandModel> GetConsumingEnumerable()
        {
            return GetConsumingEnumerable(CancellationToken.None);
        }

        public IEnumerable<CommandModel> GetConsumingEnumerable(CancellationToken cancellationToken)
        {
            cancellationToken.Register(PulseAllConsumers);

            while (!cancellationToken.IsCancellationRequested)
            {
                CommandModel command = null;

                lock (_mutex)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    if (!TryGet(out command))
                    {
                        Monitor.Wait(_mutex);
                        continue;
                    }
                }

                if (command != null)
                {
                    yield return command;
                }
            }
        }

        public void PulseAllConsumers()
        {
            // Signal all consumers to reevaluate cancellation token
            lock (_mutex)
            {
                Monitor.PulseAll(_mutex);
            }
        }

        internal bool TryGet(out CommandModel item)
        {
            var rval = true;
            item = default(CommandModel);

            lock (_mutex)
            {
                if (_items.Count == 0)
                {
                    rval = false;
                }
                else
                {
                    var startedCommands = _items.Where(c => c.Status == CommandStatus.Started)
                                                .ToList();

                    var datUpdateQueuedOrStarted = _items.Any(c =>
                        (c.Status == CommandStatus.Queued || c.Status == CommandStatus.Started) &&
                        c.Body.BlocksLibraryRefresh) ||
                        DatCatalogUpdateService.IsUpdating;

                    var libraryRefreshOrScanStarted = startedCommands.Any(c => c.Body.IsLibraryRefreshOrScan);

                    var localItem = _items.Where(c =>
                                          {
                                              if (c.Status != CommandStatus.Queued)
                                              {
                                                  return false;
                                              }

                                              // Do not start library refresh or disk scan commands while a DAT update is queued or running.
                                              if (datUpdateQueuedOrStarted && c.Body.IsLibraryRefreshOrScan)
                                              {
                                                  return false;
                                              }

                                              // Do not start a DAT update while a library refresh or disk scan is still executing.
                                              if (libraryRefreshOrScanStarted && c.Body.BlocksLibraryRefresh)
                                              {
                                                  return false;
                                              }

                                              // Allow disk-access commands on different platforms to run concurrently (up to 3),
                                              // allow ProcessMonitoredDownloadsCommand to run concurrently with rename commands,
                                              // and serialize commands that touch the same platform or global disk paths.
                                              if (startedCommands.Any(x => x.Body.RequiresDiskAccess))
                                              {
                                                  if (!c.Body.RequiresDiskAccess)
                                                  {
                                                      return true;
                                                  }

                                                  var runningDiskCommands = startedCommands
                                                      .Where(x => x.Body.RequiresDiskAccess)
                                                      .ToList();

                                                  if (runningDiskCommands.Count < 3)
                                                  {
                                                      var hasCandidateScope = TryGetScopedPlatformIds(c.Body, out var candidatePlatformIds);
                                                      var hasConflict = false;

                                                      foreach (var running in runningDiskCommands)
                                                      {
                                                          if (CanRunConcurrentlyWithDiskCommand(c.Body, running.Body))
                                                          {
                                                              continue;
                                                          }

                                                          if (hasCandidateScope &&
                                                              TryGetScopedPlatformIds(running.Body, out var runningPlatformIds) &&
                                                              !candidatePlatformIds.Overlaps(runningPlatformIds))
                                                          {
                                                              continue;
                                                          }

                                                          hasConflict = true;
                                                          break;
                                                      }

                                                      if (!hasConflict)
                                                      {
                                                          return true;
                                                      }
                                                  }

                                                  return false;
                                              }

                                              // If an executing command is long running then skip any exclusive commands until
                                              // they complete. A lower priority or later queued task could be returned
                                              // instead, but that will allow other tasks to execute while waiting for exclusive
                                              // execution.
                                              if (startedCommands.Any(x => x.Body.IsLongRunning))
                                              {
                                                  return !c.Body.IsExclusive;
                                              }

                                              return true;
                                          })
                                          .OrderByDescending(c => c.Priority)
                                          .ThenBy(c => c.QueuedAt)
                                          .FirstOrDefault();

                    // Nothing queued that meets the requirements
                    if (localItem == null)
                    {
                        rval = false;
                    }

                    // If any executing command is exclusive don't want return another command until it completes.
                    else if (startedCommands.Any(c => c.Body.IsExclusive))
                    {
                        rval = false;
                    }

                    // If the next command to execute is exclusive wait for executing commands to complete.
                    // This will prevent other tasks from starting so the exclusive task executes in the order it should.
                    else if (localItem.Body.IsExclusive && startedCommands.Any())
                    {
                        rval = false;
                    }

                    // A command ready to execute
                    else
                    {
                        localItem.StartedAt = DateTime.UtcNow;
                        localItem.Status = CommandStatus.Started;

                        item = localItem;
                    }
                }
            }

            return rval;
        }

        private static bool IsRenameCommand(Command command)
        {
            return command is RenameFilesCommand || command is RenamePlatformCommand;
        }

        private static bool CanRunConcurrentlyWithDiskCommand(Command candidate, Command running)
        {
            return (candidate is ProcessMonitoredDownloadsCommand && IsRenameCommand(running)) ||
                   (IsRenameCommand(candidate) && running is ProcessMonitoredDownloadsCommand);
        }

        private static bool TryGetScopedPlatformIds(Command command, out HashSet<int> platformIds)
        {
            platformIds = null;

            switch (command)
            {
                case RenameFilesCommand renameFiles when renameFiles.PlatformId > 0:
                    platformIds = new HashSet<int> { renameFiles.PlatformId };
                    return true;
                case MovePlatformCommand movePlatform when movePlatform.PlatformId > 0:
                    platformIds = new HashSet<int> { movePlatform.PlatformId };
                    return true;
                case RenamePlatformCommand renamePlatform when renamePlatform.PlatformIds != null && renamePlatform.PlatformIds.Any():
                    platformIds = renamePlatform.PlatformIds.Where(id => id > 0).ToHashSet();
                    return platformIds.Count > 0;
                case DeletePlatformFilesCommand deletePlatform when deletePlatform.PlatformIds != null && deletePlatform.PlatformIds.Any():
                    platformIds = deletePlatform.PlatformIds.Where(id => id > 0).ToHashSet();
                    return platformIds.Count > 0;
                case BulkMovePlatformCommand bulkMove when bulkMove.Series != null && bulkMove.Series.Any():
                    platformIds = bulkMove.Series.Select(s => s.PlatformId).Where(id => id > 0).ToHashSet();
                    return platformIds.Count > 0;
                default:
                    return false;
            }
        }
    }
}
