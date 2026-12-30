using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using Controllarr.Common.Cache;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.MediaCover
{
    public interface IMapCoversToLocal
    {
        void ConvertToLocalUrls(int platformId, IEnumerable<MediaCover> covers, DateTime? added = null);
        string GetCoverPath(int platformId, MediaCoverTypes coverType, int? height = null);
    }

    public class MediaCoverService :
        IHandleAsync<PlatformUpdatedEvent>,
        IHandleAsync<PlatformDeletedEvent>,
        IMapCoversToLocal
    {
        private readonly IMediaCoverProxy _mediaCoverProxy;
        private readonly IImageResizer _resizer;
        private readonly IHttpClient _httpClient;
        private readonly IDiskProvider _diskProvider;
        private readonly ICoverExistsSpecification _coverExistsSpecification;
        private readonly IConfigFileProvider _configFileProvider;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        private readonly ICached<bool> _coverExistsCache;
        private readonly string _coverRootFolder;

        // ImageSharp is slow on ARM (no hardware acceleration on mono yet)
        // So limit the number of concurrent resizing tasks
        private static readonly SemaphoreSlim Semaphore = new((int)Math.Ceiling(Environment.ProcessorCount / 2.0));

        private static readonly TimeSpan CoverExistsCheckWindow = TimeSpan.FromDays(1);

        public MediaCoverService(IMediaCoverProxy mediaCoverProxy,
                                 IImageResizer resizer,
                                 IHttpClient httpClient,
                                 IDiskProvider diskProvider,
                                 IAppFolderInfo appFolderInfo,
                                 ICoverExistsSpecification coverExistsSpecification,
                                 IConfigFileProvider configFileProvider,
                                 IEventAggregator eventAggregator,
                                 ICacheManager cacheManager,
                                 Logger logger)
        {
            _mediaCoverProxy = mediaCoverProxy;
            _resizer = resizer;
            _httpClient = httpClient;
            _diskProvider = diskProvider;
            _coverExistsSpecification = coverExistsSpecification;
            _configFileProvider = configFileProvider;
            _eventAggregator = eventAggregator;
            _logger = logger;

            _coverExistsCache = cacheManager.GetCache<bool>(GetType(), "coverExists");
            _coverRootFolder = appFolderInfo.GetMediaCoverPath();
        }

        public string GetCoverPath(int platformId, MediaCoverTypes coverType, int? height = null)
        {
            var heightSuffix = height.HasValue ? $"-{height}" : "";

            return Path.Combine(GetSeriesCoverPath(platformId), coverType.ToString().ToLowerInvariant() + heightSuffix + GetExtension(coverType));
        }

        public void ConvertToLocalUrls(int platformId, IEnumerable<MediaCover> covers, DateTime? added = null)
        {
            if (platformId == 0)
            {
                // Series isn't in Controllarr yet, map via a proxy to circumvent referrer issues
                foreach (var mediaCover in covers)
                {
                    if (TryGetLocalContentPath(mediaCover, out var contentPath))
                    {
                        mediaCover.RemoteUrl = contentPath;
                        mediaCover.Url = _configFileProvider.UrlBase + contentPath;
                        continue;
                    }

                    mediaCover.Url = _mediaCoverProxy.RegisterUrl(mediaCover.RemoteUrl);
                }
            }
            else
            {
                foreach (var mediaCover in covers)
                {
                    if (mediaCover.CoverType == MediaCoverTypes.Unknown)
                    {
                        continue;
                    }

                    if (TryGetLocalContentPath(mediaCover, out var contentPath))
                    {
                        mediaCover.RemoteUrl = contentPath;
                        mediaCover.Url = _configFileProvider.UrlBase + contentPath;
                        continue;
                    }

                    mediaCover.Url = _configFileProvider.UrlBase + @"/MediaCover/" + platformId + "/" + mediaCover.CoverType.ToString().ToLowerInvariant() + GetExtension(mediaCover.CoverType);

                    if (mediaCover.RemoteUrl.IsNotNullOrWhiteSpace() && CoverExists(platformId, mediaCover.CoverType, added))
                    {
                        mediaCover.Url += "?h=" + mediaCover.RemoteUrl.SHA256Hash()[..20];
                    }
                }
            }
        }

        private bool TryGetLocalContentPath(MediaCover cover, out string contentPath)
        {
            var urlBase = _configFileProvider.UrlBase;
            var candidates = new[] { cover.RemoteUrl, cover.Url };

            foreach (var candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                if (candidate.StartsWith("/Content/Images/", StringComparison.OrdinalIgnoreCase))
                {
                    contentPath = candidate;
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(urlBase) &&
                    candidate.StartsWith(urlBase + "/Content/Images/", StringComparison.OrdinalIgnoreCase))
                {
                    contentPath = candidate[urlBase.Length..];
                    return true;
                }
            }

            contentPath = null;
            return false;
        }

        private bool CoverExists(int platformId, MediaCoverTypes coverType, DateTime? added)
        {
            if (!IsRecentlyAdded(added))
            {
                return true;
            }

            var filePath = GetCoverPath(platformId, coverType);

            return _coverExistsCache.Get(filePath, () => _diskProvider.FileExists(filePath));
        }

        private static bool IsRecentlyAdded(DateTime? added)
        {
            return added > DateTime.UtcNow - CoverExistsCheckWindow;
        }

        private void RemoveCoverExistsCache(Platform series)
        {
            foreach (var cover in series.Images)
            {
                _coverExistsCache.Remove(GetCoverPath(series.Id, cover.CoverType));
            }
        }

        private string GetSeriesCoverPath(int platformId)
        {
            return Path.Combine(_coverRootFolder, platformId.ToString());
        }

        private bool EnsureCovers(Platform series)
        {
            var updated = false;
            var toResize = new List<Tuple<MediaCover, bool>>();

            foreach (var cover in series.Images)
            {
                if (cover.CoverType == MediaCoverTypes.Unknown)
                {
                    continue;
                }

                if (TryGetLocalContentPath(cover, out _))
                {
                    continue;
                }

                var fileName = GetCoverPath(series.Id, cover.CoverType);
                var alreadyExists = false;

                try
                {
                    alreadyExists = _coverExistsSpecification.AlreadyExists(cover.RemoteUrl, fileName);

                    if (!alreadyExists)
                    {
                        DownloadCover(series, cover);
                        updated = true;
                    }

                    if (IsRecentlyAdded(series.Added))
                    {
                        _coverExistsCache.Set(fileName, true);
                    }
                }
                catch (HttpException e)
                {
                    _logger.Warn("Couldn't download media cover for {0}. {1}", series, e.Message);
                }
                catch (WebException e)
                {
                    _logger.Warn("Couldn't download media cover for {0}. {1}", series, e.Message);
                }
                catch (Exception e)
                {
                    _logger.Error(e, "Couldn't download media cover for {0}", series);
                }

                toResize.Add(Tuple.Create(cover, alreadyExists));
            }

            try
            {
                Semaphore.Wait();

                foreach (var tuple in toResize)
                {
                    EnsureResizedCovers(series, tuple.Item1, !tuple.Item2);
                }
            }
            finally
            {
                Semaphore.Release();
            }

            return updated;
        }

        private void DownloadCover(Platform series, MediaCover cover)
        {
            var fileName = GetCoverPath(series.Id, cover.CoverType);

            _logger.Info("Downloading {0} for {1} {2}", cover.CoverType, series, cover.RemoteUrl);
            _httpClient.DownloadFile(cover.RemoteUrl, fileName);
        }

        private void EnsureResizedCovers(Platform series, MediaCover cover, bool forceResize)
        {
            int[] heights;

            switch (cover.CoverType)
            {
                default:
                    return;

                case MediaCoverTypes.Poster:
                case MediaCoverTypes.Headshot:
                    heights = new[] { 500, 250 };
                    break;

                case MediaCoverTypes.Banner:
                    heights = new[] { 70, 35 };
                    break;

                case MediaCoverTypes.Fanart:
                case MediaCoverTypes.Screenshot:
                    heights = new[] { 360, 180 };
                    break;
            }

            foreach (var height in heights)
            {
                var mainFileName = GetCoverPath(series.Id, cover.CoverType);
                var resizeFileName = GetCoverPath(series.Id, cover.CoverType, height);

                if (forceResize || !_diskProvider.FileExists(resizeFileName) || _diskProvider.GetFileSize(resizeFileName) == 0)
                {
                    _logger.Debug("Resizing {0}-{1} for {2}", cover.CoverType, height, series);

                    try
                    {
                        _resizer.Resize(mainFileName, resizeFileName, height);
                    }
                    catch
                    {
                        _logger.Debug("Couldn't resize media cover {0}-{1} for {2}, using full size image instead.", cover.CoverType, height, series);
                    }
                }
            }
        }

        private static string GetExtension(MediaCoverTypes coverType)
        {
            return coverType switch
            {
                MediaCoverTypes.Clearlogo => ".png",
                _ => ".jpg"
            };
        }

        public void HandleAsync(PlatformUpdatedEvent message)
        {
            var updated = EnsureCovers(message.Series);

            _eventAggregator.PublishEvent(new MediaCoversUpdatedEvent(message.Series, updated));
        }

        public void HandleAsync(PlatformDeletedEvent message)
        {
            foreach (var series in message.Series)
            {
                RemoveCoverExistsCache(series);

                var path = GetSeriesCoverPath(series.Id);
                if (_diskProvider.FolderExists(path))
                {
                    _diskProvider.DeleteFolder(path, true);
                }
            }
        }
    }
}
