using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Games;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.Messaging;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IPlatformService
    {
        Platform GetSeries(int platformId);
        List<Platform> GetSeries(IEnumerable<int> platformIds);
        Platform AddSeries(Platform newSeries);
        List<Platform> AddSeries(List<Platform> newSeries);
        Platform FindByCatalogId(int catalogId);
        Platform FindByTitle(string title);
        Platform FindByTitle(string title, int year);
        Platform FindByTitleInexact(string title);
        Platform FindByPath(string path);
        void DeleteSeries(List<int> platformIds, bool deleteFiles);
        bool IsSeriesDeletedWithFiles(int platformId);
        List<Platform> GetAllSeries();
        Dictionary<int, int> AllPlatformCatalogIds();
        Dictionary<int, string> GetAllSeriesPaths();
        Dictionary<int, List<int>> GetAllSeriesTags();
        List<Platform> AllForTag(int tagId);
        Dictionary<int, int> GetAllSeriesQualityProfiles();
        Platform UpdateSeries(Platform series, bool updateEpisodesToMatchSeason = true, bool publishUpdatedEvent = true);
        List<Platform> UpdateSeries(List<Platform> series, bool moveFiles);
        Platform UpdateSeries(Platform series, string sourcePath, string destinationPath, bool moveFiles);
        void EnsureMonitoredForGames(IEnumerable<Game> games);
        bool SeriesPathExists(string folder);
        void RemoveAddOptions(Platform series);
        void UpdateTags(List<Platform> series);
    }

    public class PlatformService : IPlatformService, IHandle<ApplicationStartedEvent>
    {
        private readonly ISeriesRepository _seriesRepository;
        private readonly IEventAggregator _eventAggregator;
        private readonly IGameService _episodeService;
        private readonly IBuildSeriesPaths _seriesPathBuilder;
        private static readonly ConcurrentDictionary<int, bool> DeletedSeriesWithFiles = new();

        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public PlatformService(ISeriesRepository seriesRepository,
                             IEventAggregator eventAggregator,
                             IGameService episodeService,
                             IBuildSeriesPaths seriesPathBuilder,
                             IManageCommandQueue commandQueueManager,
                             Logger logger,
                             IConfigService configService = null)
        {
            _seriesRepository = seriesRepository;
            _eventAggregator = eventAggregator;
            _episodeService = episodeService;
            _seriesPathBuilder = seriesPathBuilder;
            _commandQueueManager = commandQueueManager;
            _configService = configService;
            _logger = logger;
        }

        public Platform GetSeries(int platformId)
        {
            return _seriesRepository.Get(platformId);
        }

        public List<Platform> GetSeries(IEnumerable<int> platformIds)
        {
            return _seriesRepository.Get(platformIds).ToList();
        }

        public Platform AddSeries(Platform newSeries)
        {
            _seriesRepository.Insert(newSeries);
            DeletedSeriesWithFiles.TryRemove(newSeries.Id, out _);
            _eventAggregator.PublishEvent(new PlatformAddedEvent(GetSeries(newSeries.Id)));

            return newSeries;
        }

        public List<Platform> AddSeries(List<Platform> newSeries)
        {
            _seriesRepository.InsertMany(newSeries);
            foreach (var s in newSeries)
            {
                DeletedSeriesWithFiles.TryRemove(s.Id, out _);
            }

            _eventAggregator.PublishEvent(new PlatformImportedEvent(newSeries.Select(s => s.Id).ToList()));

            return newSeries;
        }

        public Platform FindByCatalogId(int catalogId)
        {
            return _seriesRepository.FindByCatalogId(catalogId);
        }

        public Platform FindByTitle(string title)
        {
            return _seriesRepository.FindByTitle(title.CleanSeriesTitle());
        }

        public Platform FindByTitleInexact(string title)
        {
            // find any series clean title within the provided release title
            var cleanTitle = title.CleanSeriesTitle();
            var list = _seriesRepository.FindByTitleInexact(cleanTitle);
            if (!list.Any())
            {
                // no series matched
                return null;
            }

            var detectedPlatforms = PlatformCompatibilityValidator.DetectPlatforms(title);
            if (detectedPlatforms.Count > 0)
            {
                list = list.Where(s =>
                {
                    var seriesSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(s.TitleSlug, s.Title);
                    return detectedPlatforms.Any(d => PlatformCompatibilityValidator.IsPlatformMatch(d, seriesSlug));
                }).ToList();

                if (!list.Any())
                {
                    return null;
                }
            }

            if (list.Count == 1)
            {
                // return the first series if there is only one
                return list.Single();
            }

            // build ordered list of series by position in the search string
            var query =
                list.Select(series => new
                {
                    position = cleanTitle.IndexOf(series.CleanTitle),
                    length = series.CleanTitle.Length,
                    series = series
                })
                    .Where(s => (s.position >= 0))
                    .ToList()
                    .OrderBy(s => s.position)
                    .ThenByDescending(s => s.length)
                    .ToList();

            // get the leftmost series that is the longest
            // series are usually the first thing in release title, so we select the leftmost and longest match
            var match = query.First().series;

            _logger.Debug("Multiple platforms matched {0} from title {1}", match.Title, title);
            foreach (var entry in list)
            {
                _logger.Debug("Multiple platform match candidate: {0} cleantitle: {1}", entry.Title, entry.CleanTitle);
            }

            return match;
        }

        public Platform FindByPath(string path)
        {
            return _seriesRepository.FindByPath(path);
        }

        public Platform FindByTitle(string title, int year)
        {
            return _seriesRepository.FindByTitle(title.CleanSeriesTitle(), year);
        }

        public void DeleteSeries(List<int> platformIds, bool deleteFiles)
        {
            if (deleteFiles && platformIds != null)
            {
                foreach (var id in platformIds)
                {
                    DeletedSeriesWithFiles[id] = true;
                }
            }

            var series = _seriesRepository.Get(platformIds).ToList();
            _seriesRepository.DeleteMany(platformIds);
            _eventAggregator.PublishEvent(new PlatformDeletedEvent(series, deleteFiles));
        }

        public bool IsSeriesDeletedWithFiles(int platformId)
        {
            return DeletedSeriesWithFiles.TryGetValue(platformId, out var deleted) && deleted;
        }

        public List<Platform> GetAllSeries()
        {
            return _seriesRepository.All().ToList();
        }

        public Dictionary<int, int> AllPlatformCatalogIds()
        {
            return _seriesRepository.AllPlatformCatalogIds();
        }

        public Dictionary<int, string> GetAllSeriesPaths()
        {
            return _seriesRepository.AllSeriesPaths();
        }

        public Dictionary<int, List<int>> GetAllSeriesTags()
        {
            return _seriesRepository.AllSeriesTags();
        }

        public Dictionary<int, int> GetAllSeriesQualityProfiles()
        {
            return _seriesRepository.AllSeriesQualityProfiles();
        }

        public List<Platform> AllForTag(int tagId)
        {
            return GetAllSeries().Where(s => s.Tags.Contains(tagId))
                                 .ToList();
        }

        // updateEpisodesToMatchSeason is an override for GameMonitoredService to use so a change via Season pass doesn't get nuked by the seasons loop.
        // TODO: Remove when seasons are split from series (or we come up with a better way to address this)
        public Platform UpdateSeries(Platform series, bool updateEpisodesToMatchSeason = true, bool publishUpdatedEvent = true)
        {
            var storedSeries = GetSeries(series.Id);
            var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService?.HiddenRegions);

            if (hiddenRegions.Count > 0 && series.Seasons != null)
            {
                foreach (var season in series.Seasons)
                {
                    if (hiddenRegions.Contains(season.RegionNumber))
                    {
                        season.Monitored = false;
                    }
                }
            }

            var episodeMonitoredChanged = false;

            if (updateEpisodesToMatchSeason)
            {
                if (storedSeries != null && series.Monitored != storedSeries.Monitored)
                {
                    if (series.Monitored)
                    {
                        if (series.Seasons != null)
                        {
                            foreach (var season in series.Seasons)
                            {
                                if (hiddenRegions.Contains(season.RegionNumber))
                                {
                                    season.Monitored = false;
                                    _episodeService.SetEpisodeMonitoredBySeason(series.Id, season.RegionNumber, false);
                                    episodeMonitoredChanged = true;
                                    continue;
                                }

                                season.Monitored = true;
                                _episodeService.SetEpisodeMonitoredBySeason(series.Id, season.RegionNumber, true);
                                episodeMonitoredChanged = true;
                            }
                        }

                        ApplyOneGameOneRomMonitoringIfNeeded(series, storedSeries, ref episodeMonitoredChanged);
                    }
                    else
                    {
                        if (series.Seasons != null)
                        {
                            foreach (var season in series.Seasons)
                            {
                                season.Monitored = false;
                            }
                        }

                        var allEpisodes = _episodeService.GetEpisodeBySeries(series.Id) ?? new List<Game>();
                        foreach (var ep in allEpisodes)
                        {
                            ep.Monitored = false;
                        }

                        if (allEpisodes.Any())
                        {
                            _episodeService.UpdateEpisodes(allEpisodes);
                        }

                        episodeMonitoredChanged = true;
                    }
                }
                else
                {
                    if (series.Seasons != null)
                    {
                        foreach (var season in series.Seasons)
                        {
                            var storedSeason = storedSeries?.Seasons?.FirstOrDefault(s => s.RegionNumber == season.RegionNumber);

                            if (hiddenRegions.Contains(season.RegionNumber))
                            {
                                season.Monitored = false;
                                if (storedSeason?.Monitored == true)
                                {
                                    _episodeService.SetEpisodeMonitoredBySeason(series.Id, season.RegionNumber, false);
                                    episodeMonitoredChanged = true;
                                }

                                continue;
                            }

                            if (storedSeason != null && season.Monitored != storedSeason.Monitored)
                            {
                                _episodeService.SetEpisodeMonitoredBySeason(series.Id, season.RegionNumber, season.Monitored);
                                episodeMonitoredChanged = true;
                            }
                        }
                    }

                    ApplyOneGameOneRomMonitoringIfNeeded(series, storedSeries, ref episodeMonitoredChanged);
                }
            }

            // Never update AddOptions when updating a series, keep it the same as the existing stored series.
            series.AddOptions = storedSeries.AddOptions;

            var updatedSeries = _seriesRepository.Update(series);
            if (publishUpdatedEvent)
            {
                _eventAggregator.PublishEvent(new PlatformEditedEvent(updatedSeries, storedSeries, episodeMonitoredChanged));
            }

            return updatedSeries;
        }

        private void ApplyOneGameOneRomMonitoringIfNeeded(Platform series, Platform storedSeries, ref bool episodeMonitoredChanged)
        {
            var strategyChanged = storedSeries == null ||
                                  series.CollectionStrategy != storedSeries.CollectionStrategy ||
                                  series.RevisionPreference != storedSeries.RevisionPreference ||
                                  series.EncryptionPreference != storedSeries.EncryptionPreference;

            if (strategyChanged && storedSeries != null)
            {
                _commandQueueManager.Push(new RefreshPlatformCommand(new List<int> { series.Id }, true));
            }

            if (!episodeMonitoredChanged && !strategyChanged)
            {
                return;
            }

            var allEpisodes = _episodeService.GetEpisodeBySeries(series.Id) ?? new List<Game>();
            if (!allEpisodes.Any())
            {
                return;
            }

            var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService?.HiddenRegions);
            var monitoredSeasonSet = series.Seasons != null
                ? series.Seasons.Where(s => s.Monitored && !hiddenRegions.Contains(s.RegionNumber)).Select(s => s.RegionNumber).ToHashSet()
                : new HashSet<int>();
            var preferInitial = series.RevisionPreference == RevisionPreference.InitialRelease;
            var encryptionPref = series.EncryptionPreference;

            if (series.CollectionStrategy == CollectionStrategy.Preservationist)
            {
                foreach (var item in allEpisodes)
                {
                    item.Monitored = monitoredSeasonSet.Contains(item.RegionNumber);
                }

                _episodeService.UpdateEpisodes(allEpisodes);
                episodeMonitoredChanged = true;
                return;
            }

            foreach (var ep in allEpisodes)
            {
                if (!monitoredSeasonSet.Contains(ep.RegionNumber))
                {
                    ep.Monitored = false;
                }
            }

            var groups = series.CollectionStrategy == CollectionStrategy.OneGameOneRom
                ? allEpisodes
                    .Where(e => monitoredSeasonSet.Contains(e.RegionNumber))
                    .GroupBy(e => ExtractBaseTitle(e.Title, e.FinaleType).ToLowerInvariant())
                : allEpisodes
                    .Where(e => monitoredSeasonSet.Contains(e.RegionNumber))
                    .GroupBy(e => $"{e.RegionNumber}:{ExtractBaseTitle(e.Title, e.FinaleType).ToLowerInvariant()}");

            foreach (var group in groups)
            {
                var groupList = group.ToList();

                var retailList = groupList
                    .Where(e => !GameCatalogProxy.IsPreReleaseVersion(e.FinaleType, e.Title))
                    .ToList();

                var candidateList = retailList.Count > 0 ? retailList : groupList;

                var preferredEpisodes = new HashSet<Game>();

                void AddPreferredVersionEpisodes(List<Game> candidates)
                {
                    if (candidates.Count == 0)
                    {
                        return;
                    }

                    var regionCandidates = candidates;
                    if (series.CollectionStrategy == CollectionStrategy.OneGameOneRom)
                    {
                        var bestRegion = candidates
                            .Select(c => c.RegionNumber)
                            .OrderBy(GameCatalogProxy.GetRegionPriority)
                            .FirstOrDefault();
                        regionCandidates = candidates.Where(c => c.RegionNumber == bestRegion).ToList();
                    }

                    var versionGroups = regionCandidates
                        .GroupBy(e => GameCatalogProxy.ExtractVersionOnly(e.FinaleType, e.Title))
                        .OrderBy(vg => GameCatalogProxy.GetRevisionSortOrder(vg.Key))
                        .ToList();

                    if (versionGroups.Count == 0)
                    {
                        return;
                    }

                    var chosenVersionGroup = preferInitial ? versionGroups.First() : versionGroups.Last();
                    foreach (var ep in chosenVersionGroup)
                    {
                        preferredEpisodes.Add(ep);
                    }
                }

                void ProcessCandidatePool(List<Game> pool)
                {
                    if (pool.Count == 0)
                    {
                        return;
                    }

                    var unencryptedRetail = pool
                        .Where(e => !GameCatalogProxy.IsEncryptedVersion(e.FinaleType, e.Title))
                        .ToList();
                    var encryptedRetail = pool
                        .Where(e => GameCatalogProxy.IsEncryptedVersion(e.FinaleType, e.Title))
                        .ToList();

                    if (encryptionPref == EncryptionPreference.NotEncrypted ||
                        encryptionPref == EncryptionPreference.Both)
                    {
                        if (unencryptedRetail.Count > 0)
                        {
                            AddPreferredVersionEpisodes(unencryptedRetail);
                        }
                        else if (encryptionPref == EncryptionPreference.NotEncrypted && encryptedRetail.Count > 0)
                        {
                            AddPreferredVersionEpisodes(encryptedRetail);
                        }
                    }

                    if (encryptionPref == EncryptionPreference.Encrypted ||
                        encryptionPref == EncryptionPreference.Both)
                    {
                        if (encryptedRetail.Count > 0)
                        {
                            AddPreferredVersionEpisodes(encryptedRetail);
                        }
                        else if (encryptionPref == EncryptionPreference.Encrypted && unencryptedRetail.Count > 0)
                        {
                            AddPreferredVersionEpisodes(unencryptedRetail);
                        }
                    }
                }

                var baseGamePool = candidateList.Where(e => !GameCatalogProxy.IsUpdateVersion(e.FinaleType, e.Title)).ToList();
                var patchUpdatePool = candidateList.Where(e => GameCatalogProxy.IsPatchUpdateVersion(e.FinaleType, e.Title)).ToList();
                var dlcPool = candidateList.Where(e => GameCatalogProxy.IsUpdateVersion(e.FinaleType, e.Title) && !GameCatalogProxy.IsPatchUpdateVersion(e.FinaleType, e.Title)).ToList();

                if (baseGamePool.Count > 0)
                {
                    ProcessCandidatePool(baseGamePool);
                }
                else if (patchUpdatePool.Count == 0 && dlcPool.Count == 0)
                {
                    ProcessCandidatePool(candidateList);
                }

                if (patchUpdatePool.Count > 0)
                {
                    ProcessCandidatePool(patchUpdatePool);
                }

                if (dlcPool.Count > 0)
                {
                    ProcessCandidatePool(dlcPool);
                }

                foreach (var item in groupList)
                {
                    item.Monitored = preferredEpisodes.Contains(item);
                }
            }

            _episodeService.UpdateEpisodes(allEpisodes);
            episodeMonitoredChanged = true;
        }

        private static string ExtractBaseTitle(string title, string finaleType = null)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var clean = title;
            if (!string.IsNullOrWhiteSpace(finaleType) &&
                !string.Equals(finaleType, "Retail (v1.0)", StringComparison.OrdinalIgnoreCase) &&
                clean.EndsWith($"({finaleType})", StringComparison.OrdinalIgnoreCase))
            {
                clean = clean.Substring(0, clean.Length - finaleType.Length - 2).Trim();
            }

            var parenIdx = clean.IndexOf(" (", StringComparison.Ordinal);
            var bracketIdx = clean.IndexOf(" [", StringComparison.Ordinal);
            var cutIdx = -1;
            if (parenIdx > 0 && bracketIdx > 0)
            {
                cutIdx = Math.Min(parenIdx, bracketIdx);
            }
            else if (parenIdx > 0)
            {
                cutIdx = parenIdx;
            }
            else if (bracketIdx > 0)
            {
                cutIdx = bracketIdx;
            }

            if (cutIdx > 0)
            {
                clean = clean.Substring(0, cutIdx).Trim();
            }

            clean = GameCatalogProxy.DiscTagRegex.Replace(clean, string.Empty).Trim(' ', '-', ':');
            return clean;
        }

        public void EnsureMonitoredForGames(IEnumerable<Game> games)
        {
            if (games == null)
            {
                return;
            }

            var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService?.HiddenRegions);
            foreach (var group in games.Where(g => g != null && g.PlatformId > 0 && !hiddenRegions.Contains(g.RegionNumber)).GroupBy(g => g.PlatformId))
            {
                var series = _seriesRepository.Get(group.Key);
                if (series == null)
                {
                    continue;
                }

                var updated = false;
                if (!series.Monitored)
                {
                    series.Monitored = true;
                    updated = true;
                }

                var regionNumbers = group.Select(g => g.RegionNumber).Distinct().ToHashSet();
                if (series.Seasons != null)
                {
                    foreach (var season in series.Seasons)
                    {
                        if (regionNumbers.Contains(season.RegionNumber) && !season.Monitored)
                        {
                            season.Monitored = true;
                            updated = true;
                        }
                    }
                }

                if (updated)
                {
                    UpdateSeries(series, updateEpisodesToMatchSeason: false, publishUpdatedEvent: true);
                }
            }
        }

        public List<Platform> UpdateSeries(List<Platform> series, bool moveFiles)
        {
            _logger.Debug("Updating {0} platforms", series.Count);

            var pendingMoveSeriesIds = GetSeriesIdsWithPendingMove();
            var moveQueue = new List<BulkMovePlatform>();
            string destinationRootFolder = null;

            foreach (var s in series)
            {
                _logger.Trace("Updating: {0}", s.Title);

                if (!s.RootFolderPath.IsNullOrWhiteSpace())
                {
                    if (pendingMoveSeriesIds.Contains(s.Id))
                    {
                        _logger.Warn("Platform '{0}' is already being moved from {1} to {2}, skipping path update.", s.Title, s.Path, s.PendingPath);
                    }
                    else
                    {
                        var updatedPath = _seriesPathBuilder.BuildPath(s, !moveFiles);

                        if (moveFiles)
                        {
                            s.PendingPath = updatedPath;
                            moveQueue.Add(new BulkMovePlatform { PlatformId = s.Id, SourcePath = s.Path });
                            destinationRootFolder = s.RootFolderPath;

                            _logger.Trace("Path for '{0}' will be updated from {1} to {2} after files are moved successfully", s.Title, s.Path, updatedPath);
                        }
                        else
                        {
                            s.Path = updatedPath;
                            s.PendingPath = null;

                            _logger.Trace("Changing path for {0} to {1}", s.Title, s.Path);
                        }
                    }
                }
                else
                {
                    _logger.Trace("Not changing path for: {0}", s.Title);
                }
            }

            _seriesRepository.UpdateMany(series);
            _logger.Debug("{0} platforms updated", series.Count);
            _eventAggregator.PublishEvent(new PlatformBulkEditedEvent(series));

            if (moveQueue.Any())
            {
                _commandQueueManager.Push(new BulkMovePlatformCommand
                {
                    DestinationRootFolder = destinationRootFolder,
                    Series = moveQueue
                });
            }

            return series;
        }

        public Platform UpdateSeries(Platform series, string sourcePath, string destinationPath, bool moveFiles)
        {
            var queueMove = false;

            if (GetSeriesIdsWithPendingMove().Contains(series.Id))
            {
                series.Path = sourcePath;

                _logger.Warn("Platform '{0}' is already being moved from {1} to {2}, skipping path update.", series.Title, series.Path, series.PendingPath);
            }
            else if (moveFiles)
            {
                series.Path = sourcePath;
                series.PendingPath = destinationPath;
                queueMove = true;

                _logger.Trace("Path for '{0}' will be updated from {1} to {2} after files are moved successfully", series.Title, series.Path, destinationPath);
            }
            else
            {
                series.Path = destinationPath;
                series.PendingPath = null;

                _logger.Trace("Changing path for {0} to {1}", series.Title, series.Path);
            }

            var updatedSeries = UpdateSeries(series, true, true);

            if (queueMove)
            {
                _commandQueueManager.Push(new MovePlatformCommand
                {
                    PlatformId = series.Id,
                    SourcePath = sourcePath,
                    DestinationPath = destinationPath
                },
                    trigger: CommandTrigger.Manual);
            }

            return updatedSeries;
        }

        private HashSet<int> GetSeriesIdsWithPendingMove()
        {
            var platformIds = new HashSet<int>();

            foreach (var command in _commandQueueManager.All())
            {
                if (command.Status is not (CommandStatus.Queued or CommandStatus.Started))
                {
                    continue;
                }

                if (command.Body is MovePlatformCommand moveCommand)
                {
                    platformIds.Add(moveCommand.PlatformId);
                }
                else if (command.Body is BulkMovePlatformCommand bulkCommand)
                {
                    foreach (var m in bulkCommand.Series)
                    {
                        platformIds.Add(m.PlatformId);
                    }
                }
            }

            return platformIds;
        }

        [EventHandleOrder(EventHandleOrder.Last)]
        public void Handle(ApplicationStartedEvent message)
        {
            ClearStalePendingPaths();
            EnsureBuiltInPlatformImages();
        }

        private void EnsureBuiltInPlatformImages()
        {
            try
            {
                var updatedSeries = new List<Platform>();

                foreach (var series in _seriesRepository.All())
                {
                    series.Images ??= new List<MediaCover.MediaCover>();

                    if (GameCatalogProxy.EnsureCanonicalPlatformImages(series.CatalogId, series.TitleSlug, series.Title, series.Images))
                    {
                        updatedSeries.Add(series);
                    }
                }

                if (updatedSeries.Any())
                {
                    _seriesRepository.SetFields(updatedSeries, s => s.Images);
                    _logger.Info("Normalized console images for {0} existing platform(s).", updatedSeries.Count);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to normalize built-in platform console images on startup.");
            }
        }

        private void ClearStalePendingPaths()
        {
            var seriesWithPendingPath = _seriesRepository.All()
                .Where(s => s.PendingPath.IsNotNullOrWhiteSpace())
                .ToList();

            if (seriesWithPendingPath.Empty())
            {
                return;
            }

            var pendingMoveSeriesIds = GetSeriesIdsWithPendingMove();
            var staleSeries = seriesWithPendingPath.Where(s => !pendingMoveSeriesIds.Contains(s.Id)).ToList();

            if (staleSeries.Empty())
            {
                return;
            }

            foreach (var series in staleSeries)
            {
                _logger.Warn("Platform '{0}' has a stale PendingPath ({1}) left over from an interrupted move, clearing it.", series.Title, series.PendingPath);
                series.PendingPath = null;
            }

            _seriesRepository.SetFields(staleSeries, s => s.PendingPath);
        }

        public bool SeriesPathExists(string folder)
        {
            return _seriesRepository.SeriesPathExists(folder);
        }

        public void RemoveAddOptions(Platform series)
        {
            _seriesRepository.SetFields(series, s => s.AddOptions);
        }

        public void UpdateTags(List<Platform> series)
        {
            if (series.Count == 0)
            {
                return;
            }

            _seriesRepository.SetFields(series, s => s.Tags);
            _eventAggregator.PublishEvent(new PlatformBulkEditedEvent(series));
        }
    }
}
