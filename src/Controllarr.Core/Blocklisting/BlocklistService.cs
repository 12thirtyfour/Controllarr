using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Datastore;
using Controllarr.Core.Download;
using Controllarr.Core.Indexers;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms.Events;

namespace Controllarr.Core.Blocklisting
{
    public interface IBlocklistService
    {
        bool Blocklisted(int platformId, ReleaseInfo release);
        bool BlocklistedTorrentHash(int platformId, string hash);
        PagingSpec<Blocklist> Paged(PagingSpec<Blocklist> pagingSpec);
        void Block(RemoteGame remoteGame, string message, string source);
        void Delete(int id);
        void Delete(List<int> ids);
    }

    public class BlocklistService : IBlocklistService,
                                    IExecute<ClearBlocklistCommand>,
                                    IHandle<DownloadFailedEvent>,
                                    IHandleAsync<PlatformDeletedEvent>
    {
        private readonly IBlocklistRepository _blocklistRepository;

        public BlocklistService(IBlocklistRepository blocklistRepository)
        {
            _blocklistRepository = blocklistRepository;
        }

        public bool Blocklisted(int platformId, ReleaseInfo release)
        {
            if (release.DownloadProtocol == DownloadProtocol.Torrent)
            {
                if (release is not TorrentInfo torrentInfo)
                {
                    return false;
                }

                if (torrentInfo.InfoHash.IsNotNullOrWhiteSpace())
                {
                    var blocklistedByTorrentInfohash = _blocklistRepository.BlocklistedByTorrentInfoHash(platformId, torrentInfo.InfoHash);

                    return blocklistedByTorrentInfohash.Any(b => SameTorrent(b, torrentInfo));
                }

                return _blocklistRepository.BlocklistedByTitle(platformId, release.Title)
                    .Where(b => b.Protocol == DownloadProtocol.Torrent)
                    .Any(b => SameTorrent(b, torrentInfo));
            }

            if (release.DownloadProtocol == DownloadProtocol.Http)
            {
                return _blocklistRepository.BlocklistedByTitle(platformId, release.Title)
                    .Where(b => b.Protocol == DownloadProtocol.Http)
                    .Any(b => SameReleaseByTitleSizeOrDate(b, release));
            }

            return _blocklistRepository.BlocklistedByTitle(platformId, release.Title)
                .Where(b => b.Protocol == DownloadProtocol.Usenet)
                .Any(b => SameNzb(b, release) || SameReleaseByTitleSizeOrDate(b, release));
        }

        public bool BlocklistedTorrentHash(int platformId, string hash)
        {
            return _blocklistRepository.BlocklistedByTorrentInfoHash(platformId, hash).Any(b =>
                b.TorrentInfoHash.Equals(hash, StringComparison.InvariantCultureIgnoreCase));
        }

        public PagingSpec<Blocklist> Paged(PagingSpec<Blocklist> pagingSpec)
        {
            return _blocklistRepository.GetPaged(pagingSpec);
        }

        public void Block(RemoteGame remoteGame, string message, string source)
        {
            var blocklist = new Blocklist
                            {
                                PlatformId = remoteGame.Series.Id,
                                GameIds = remoteGame.Episodes.Select(e => e.Id).ToList(),
                                SourceTitle =  remoteGame.Release.Title,
                                Quality = remoteGame.ParsedGameInfo.Quality,
                                Date = DateTime.UtcNow,
                                PublishedDate = remoteGame.Release.PublishDate,
                                Size = remoteGame.Release.Size,
                                Indexer = remoteGame.Release.Indexer,
                                Protocol = remoteGame.Release.DownloadProtocol,
                                Message = message,
                                Source = source,
                                Languages = remoteGame.ParsedGameInfo.Languages
                            };

            if (remoteGame.Release is TorrentInfo torrentRelease)
            {
                blocklist.TorrentInfoHash = torrentRelease.InfoHash;
            }

            _blocklistRepository.Insert(blocklist);
        }

        public void Delete(int id)
        {
            _blocklistRepository.Delete(id);
        }

        public void Delete(List<int> ids)
        {
            _blocklistRepository.DeleteMany(ids);
        }

        private bool SameReleaseByTitleSizeOrDate(Blocklist item, ReleaseInfo release)
        {
            if (!string.Equals(item.SourceTitle, release.Title, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (item.Size.HasValue && item.Size.Value > 0 && release.Size > 0)
            {
                if (item.Size.Value == release.Size)
                {
                    return true;
                }

                return item.PublishedDate.HasValue &&
                       Math.Abs((item.PublishedDate.Value.ToUniversalTime() - release.PublishDate.ToUniversalTime()).TotalSeconds) <= 1;
            }

            return true;
        }

        private bool SameNzb(Blocklist item, ReleaseInfo release)
        {
            return ReleaseComparer.SameNzb(new ReleaseComparerModel(item), release);
        }

        private bool SameTorrent(Blocklist item, TorrentInfo release)
        {
            return ReleaseComparer.SameTorrent(new ReleaseComparerModel(item), release);
        }

        public void Execute(ClearBlocklistCommand message)
        {
            _blocklistRepository.Purge();
        }

        public void Handle(DownloadFailedEvent message)
        {
            if (message.SkipBlocklist)
            {
                return;
            }

            var data = message.Data ?? new Dictionary<string, string>();
            var size = long.TryParse(data.GetValueOrDefault("size"), out var parsedSize) ? parsedSize : 0L;
            var protocol = Enum.TryParse<DownloadProtocol>(data.GetValueOrDefault("protocol"), true, out var parsedProtocol) &&
                           Enum.IsDefined(typeof(DownloadProtocol), parsedProtocol)
                ? parsedProtocol
                : (message.TrackedDownload?.Protocol ?? DownloadProtocol.Unknown);

            var blocklist = new Blocklist
            {
                PlatformId = message.PlatformId,
                GameIds = message.GameIds,
                SourceTitle = message.SourceTitle,
                Quality = message.Quality,
                Date = DateTime.UtcNow,
                PublishedDate = DateTime.TryParse(
                    data.GetValueOrDefault("publishedDate"),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out var parsedPublishedDate)
                    ? parsedPublishedDate
                    : DateTime.UtcNow,
                Size = size,
                Indexer = data.GetValueOrDefault("indexer"),
                Protocol = protocol,
                Message = message.Message,
                Source = message.Source,
                Languages = message.Languages,
                TorrentInfoHash = message.TrackedDownload?.Protocol == DownloadProtocol.Torrent
                    ? message.TrackedDownload.DownloadItem?.DownloadId
                    : data.GetValueOrDefault("torrentInfoHash", null)
            };

            if (Enum.TryParse(data.GetValueOrDefault("indexerFlags"), true, out IndexerFlags flags))
            {
                blocklist.IndexerFlags = flags;
            }

            if (Enum.TryParse(data.GetValueOrDefault("releaseType"), true, out ReleaseType releaseType))
            {
                blocklist.ReleaseType = releaseType;
            }

            _blocklistRepository.Insert(blocklist);
        }

        public void HandleAsync(PlatformDeletedEvent message)
        {
            _blocklistRepository.DeleteForSeriesIds(message.Series.Select(m => m.Id).ToList());
        }
    }
}
