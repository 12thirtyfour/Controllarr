using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.IndexerSearch
{
    internal sealed class BulkGrabDeduper
    {
        private readonly HashSet<string> _grabbedKeys = new(StringComparer.OrdinalIgnoreCase);

        public List<DownloadDecision> FilterDuplicates(List<DownloadDecision> decisions)
        {
            if (decisions == null || decisions.Count == 0 || _grabbedKeys.Count == 0)
            {
                return decisions;
            }

            return decisions
                .Where(d => !d.Approved || !IsAlreadyGrabbed(d.RemoteEpisode?.Release))
                .ToList();
        }

        public void RecordGrabbed(IEnumerable<DownloadDecision> grabbed)
        {
            if (grabbed == null)
            {
                return;
            }

            foreach (var decision in grabbed)
            {
                var release = decision?.RemoteEpisode?.Release;
                if (release == null)
                {
                    continue;
                }

                foreach (var key in GetKeys(release))
                {
                    _grabbedKeys.Add(key);
                }
            }
        }

        private bool IsAlreadyGrabbed(ReleaseInfo release)
        {
            return release != null && GetKeys(release).Any(_grabbedKeys.Contains);
        }

        private static IEnumerable<string> GetKeys(ReleaseInfo release)
        {
            if (!string.IsNullOrWhiteSpace(release.DownloadUrl))
            {
                yield return "url:" + release.DownloadUrl.Trim();
            }

            if (!string.IsNullOrWhiteSpace(release.Guid))
            {
                yield return "guid:" + release.Guid.Trim();
            }

            if (release is TorrentInfo torrent && !string.IsNullOrWhiteSpace(torrent.InfoHash))
            {
                yield return "hash:" + torrent.InfoHash.Trim();
            }

            if (!string.IsNullOrWhiteSpace(release.Title))
            {
                yield return "title:" + release.Title.Trim();
            }
        }
    }

    internal static class CollectionSearchHelper
    {
        public static bool TryGrabCollection(
            ISearchForReleases releaseSearchService,
            IProcessDownloadDecisions processDownloadDecisions,
            Logger logger,
            int seriesId,
            bool userInvokedSearch)
        {
            try
            {
                logger.ProgressInfo("Searching for platform collection before individual ROMs...");

                var decisions = releaseSearchService
                    .PlatformCollectionSearch(seriesId, userInvokedSearch, false)
                    .GetAwaiter()
                    .GetResult();
                var processed = processDownloadDecisions
                    .ProcessDecisions(decisions)
                    .GetAwaiter()
                    .GetResult();

                if (processed.Grabbed.Count > 0)
                {
                    logger.ProgressInfo("Collection search grabbed {0} release(s); skipping individual ROM search while collection downloads.", processed.Grabbed.Count);
                    return true;
                }

                logger.ProgressInfo("No collection release grabbed; moving on to individual ROM search.");
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Unable to search for platform collection; moving on to individual ROM search.");
            }

            return false;
        }
    }
}
