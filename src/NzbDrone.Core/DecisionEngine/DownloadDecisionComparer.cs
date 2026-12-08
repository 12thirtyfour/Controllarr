using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Profiles.Delay;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.DecisionEngine
{
    public class DownloadDecisionComparer : IComparer<DownloadDecision>
    {
        private static readonly Regex CollectionYearRegex = new Regex(@"\b(20(?:1[5-9]|2[0-9]|30))\b", RegexOptions.Compiled);
        private static readonly Regex NkitRegex = new Regex(@"(\.nkit\.|\bnkit\b|\(nkit\)|\[nkit\])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly IConfigService _configService;
        private readonly IDelayProfileService _delayProfileService;

        public delegate int CompareDelegate(DownloadDecision x, DownloadDecision y);
        public delegate int CompareDelegate<TSubject, TValue>(DownloadDecision x, DownloadDecision y);

        public DownloadDecisionComparer(IConfigService configService, IDelayProfileService delayProfileService)
        {
            _configService = configService;
            _delayProfileService = delayProfileService;
        }

        public int Compare(DownloadDecision x, DownloadDecision y)
        {
            var comparers = new List<CompareDelegate>
            {
                CompareQuality,
                CompareCustomFormatScore,
                CompareProtocol,
                CompareDatHashVerified,
                ComparePrimaryArchiveRank,
                CompareNkitScrubbed,
                CompareEpisodeCount,
                CompareEpisodeNumber,
                CompareCollectionPreservationQuality,
                CompareCollectionStrategy,
                CompareIndexerPriority,
                ComparePeersIfTorrent,
                CompareAgeIfUsenet,
                CompareSize
            };

            return comparers.Select(comparer => comparer(x, y)).FirstOrDefault(result => result != 0);
        }

        private int CompareCollectionPreservationQuality(DownloadDecision x, DownloadDecision y)
        {
            if (!IsCollectionPackage(x) || !IsCollectionPackage(y))
            {
                return 0;
            }

            var series = x.RemoteEpisode?.Series ?? y.RemoteEpisode?.Series;
            var strategy = series?.CollectionStrategy ?? Games.CollectionStrategy.OneGameOneRom;

            var xScore = GetCollectionPreservationScore(x.RemoteEpisode?.Release?.Title, x.RemoteEpisode?.Release?.DownloadUrl, strategy);
            var yScore = GetCollectionPreservationScore(y.RemoteEpisode?.Release?.Title, y.RemoteEpisode?.Release?.DownloadUrl, strategy);

            return xScore.CompareTo(yScore);
        }

        private static bool IsCollectionPackage(DownloadDecision decision)
        {
            return decision?.RemoteEpisode?.ParsedEpisodeInfo?.FullSeason == true ||
                   decision?.RemoteEpisode?.ParsedRomInfo?.IsFullSetArchive == true;
        }

        private static int GetCollectionPreservationScore(string title, string downloadUrl, Games.CollectionStrategy strategy)
        {
            var score = 0;

            if (!string.IsNullOrWhiteSpace(downloadUrl))
            {
                if (downloadUrl.Contains("/compress/", StringComparison.OrdinalIgnoreCase))
                {
                    score -= 20;
                }
                else if (downloadUrl.Contains("/download/", StringComparison.OrdinalIgnoreCase) &&
                         (downloadUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                          downloadUrl.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) ||
                          downloadUrl.EndsWith(".rar", StringComparison.OrdinalIgnoreCase)))
                {
                    score += 15;
                }
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                return score;
            }

            if (title.Contains("No-Intro", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Redump", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("HTGDB", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Hearto", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("SmokeMonster", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Myrient", StringComparison.OrdinalIgnoreCase))
            {
                score += 30;
            }
            else if (title.Contains("TOSEC", StringComparison.OrdinalIgnoreCase))
            {
                score += 15;
            }

            if (title.Contains("1G1R", StringComparison.OrdinalIgnoreCase))
            {
                score += strategy == Games.CollectionStrategy.Preservationist ? 5 : 25;
            }

            var yearMatch = CollectionYearRegex.Match(title);
            if (yearMatch.Success && int.TryParse(yearMatch.Groups[1].Value, out var year))
            {
                score += Math.Clamp(year - 2015, 0, 15);
            }

            if (title.Contains("GoodNES", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("GoodSNES", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("GoodGen", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("GoodGBA", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("GoodGBx", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("GoodN64", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("GoodTools", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("GoodSet", StringComparison.OrdinalIgnoreCase))
            {
                score -= 40;
            }

            if (title.Contains("All-in-One", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("All in One", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Multi-System", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Multi System", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Mega Pack", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Hyperspin", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("LaunchBox", StringComparison.OrdinalIgnoreCase))
            {
                score -= 35;
            }

            return score;
        }

        private int CompareCollectionStrategy(DownloadDecision x, DownloadDecision y)
        {
            var series = x.RemoteEpisode.Series ?? y.RemoteEpisode.Series;
            if (series == null)
            {
                return 0;
            }

            var xRomInfo = x.RemoteEpisode.ParsedRomInfo;
            var yRomInfo = y.RemoteEpisode.ParsedRomInfo;

            if (xRomInfo == null && yRomInfo == null)
            {
                return 0;
            }

            if (xRomInfo == null)
            {
                return -1;
            }

            if (yRomInfo == null)
            {
                return 1;
            }

            // Pinned versions take precedence over everything else
            var pinnedVersion = series.PinnedVersion;
            if (!string.IsNullOrWhiteSpace(pinnedVersion))
            {
                var xIsPinned = xRomInfo.Version == pinnedVersion || xRomInfo.Revision == pinnedVersion;
                var yIsPinned = yRomInfo.Version == pinnedVersion || yRomInfo.Revision == pinnedVersion;

                if (xIsPinned && !yIsPinned)
                {
                    return 1;
                }

                if (yIsPinned && !xIsPinned)
                {
                    return -1;
                }
            }

            // 1G1R Tie-Breaking: Demos, Protos, Betas, and Samples are never considered for 1G1R
            if (series.CollectionStrategy != Games.CollectionStrategy.Preservationist)
            {
                var xPreRelease = IsPreReleaseRom(xRomInfo);
                var yPreRelease = IsPreReleaseRom(yRomInfo);
                if (xPreRelease != yPreRelease)
                {
                    return xPreRelease ? -1 : 1;
                }
            }

            if (series.CollectionStrategy == Games.CollectionStrategy.OneGameOneRom ||
                (series.CollectionStrategy == Games.CollectionStrategy.OneGamePerRegionPerConsole &&
                 string.Equals(xRomInfo.Regions?.FirstOrDefault(), yRomInfo.Regions?.FirstOrDefault(), StringComparison.OrdinalIgnoreCase)))
            {
                // Revision Preference tie-breaking
                if (!string.IsNullOrWhiteSpace(xRomInfo.Revision) && !string.IsNullOrWhiteSpace(yRomInfo.Revision))
                {
                    var xRev = xRomInfo.Revision;
                    var yRev = yRomInfo.Revision;

                    if (xRev != yRev)
                    {
                        var comparison = string.Compare(xRev, yRev, StringComparison.OrdinalIgnoreCase);
                        if (series.RevisionPreference == Games.RevisionPreference.LatestRevision)
                        {
                            return comparison; // Highest revision wins under OrderByDescending
                        }

                        return comparison * -1; // Initial release wins under OrderByDescending
                    }
                }
                else if (string.IsNullOrWhiteSpace(xRomInfo.Revision) != string.IsNullOrWhiteSpace(yRomInfo.Revision))
                {
                    var xHasRevision = !string.IsNullOrWhiteSpace(xRomInfo.Revision);
                    var yHasRevision = !string.IsNullOrWhiteSpace(yRomInfo.Revision);

                    if (series.RevisionPreference == Games.RevisionPreference.LatestRevision)
                    {
                        return xHasRevision ? 1 : -1;
                    }

                    return xHasRevision ? -1 : 1;
                }
            }

            return 0;
        }

        private static bool IsPreReleaseRom(ParsedRomInfo romInfo)
        {
            if (romInfo == null)
            {
                return false;
            }

            if (romInfo.DumpTags != null && romInfo.DumpTags.Any(t =>
                t.StartsWith("Proto", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("Beta", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("Demo", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("Sample", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("Promo", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var raw = romInfo.ReleaseTitle ?? string.Empty;
            return raw.Contains("(Proto", StringComparison.OrdinalIgnoreCase) ||
                   raw.Contains("(Beta", StringComparison.OrdinalIgnoreCase) ||
                   raw.Contains("(Demo", StringComparison.OrdinalIgnoreCase) ||
                   raw.Contains("(Sample", StringComparison.OrdinalIgnoreCase);
        }

        private int CompareBy<TSubject, TValue>(TSubject left, TSubject right, Func<TSubject, TValue> funcValue)
            where TValue : IComparable<TValue>
        {
            var leftValue = funcValue(left);
            var rightValue = funcValue(right);

            return leftValue.CompareTo(rightValue);
        }

        private int CompareByReverse<TSubject, TValue>(TSubject left, TSubject right, Func<TSubject, TValue> funcValue)
            where TValue : IComparable<TValue>
        {
            return CompareBy(left, right, funcValue) * -1;
        }

        private int CompareAll(params int[] comparers)
        {
            return comparers.Select(comparer => comparer).FirstOrDefault(result => result != 0);
        }

        private int CompareIndexerPriority(DownloadDecision x, DownloadDecision y)
        {
            return CompareByReverse(x.RemoteEpisode.Release, y.RemoteEpisode.Release, release => release.IndexerPriority);
        }

        private int CompareQuality(DownloadDecision x, DownloadDecision y)
        {
            var xProfile = x.RemoteEpisode?.Series?.QualityProfile?.Value;
            var yProfile = y.RemoteEpisode?.Series?.QualityProfile?.Value;

            if (xProfile?.Items != null && xProfile.Items.Count > 0 &&
                yProfile?.Items != null && yProfile.Items.Count > 0)
            {
                if (_configService.DownloadPropersAndRepacks == ProperDownloadTypes.DoNotPrefer)
                {
                    return CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode => remoteEpisode.Series.QualityProfile.Value.GetIndex(remoteEpisode.ParsedEpisodeInfo.Quality.Quality));
                }

                return CompareAll(
                    CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode => remoteEpisode.Series.QualityProfile.Value.GetIndex(remoteEpisode.ParsedEpisodeInfo.Quality.Quality)),
                    CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode => remoteEpisode.ParsedEpisodeInfo.Quality.Revision));
            }

            var xQuality = x.RemoteEpisode?.ParsedEpisodeInfo?.Quality;
            var yQuality = y.RemoteEpisode?.ParsedEpisodeInfo?.Quality;

            if (xQuality == null && yQuality == null)
            {
                return 0;
            }

            if (xQuality == null)
            {
                return -1;
            }

            if (yQuality == null)
            {
                return 1;
            }

            var xId = xQuality.Quality?.Id ?? 0;
            var yId = yQuality.Quality?.Id ?? 0;

            if (xId != yId)
            {
                return xId.CompareTo(yId);
            }

            if (_configService.DownloadPropersAndRepacks == ProperDownloadTypes.DoNotPrefer)
            {
                return 0;
            }

            return xQuality.Revision.CompareTo(yQuality.Revision);
        }

        private int CompareCustomFormatScore(DownloadDecision x, DownloadDecision y)
        {
            return CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteMovie => remoteMovie.CustomFormatScore);
        }

        private int CompareProtocol(DownloadDecision x, DownloadDecision y)
        {
            var result = CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
            {
                var delayProfile = _delayProfileService.BestForTags(remoteEpisode.Series.Tags);
                var downloadProtocol = remoteEpisode.Release.DownloadProtocol;

                if (delayProfile?.ProtocolPriority != null && delayProfile.ProtocolPriority.Count > 0)
                {
                    var index = delayProfile.ProtocolPriority.IndexOf(downloadProtocol);
                    return index >= 0 ? delayProfile.ProtocolPriority.Count - index : 0;
                }

                if (delayProfile != null && delayProfile.PreferredProtocol != DownloadProtocol.Unknown)
                {
                    return downloadProtocol == delayProfile.PreferredProtocol ? 1 : 0;
                }

                return downloadProtocol switch
                {
                    DownloadProtocol.Http => 3,
                    DownloadProtocol.Torrent => 2,
                    DownloadProtocol.Usenet => 1,
                    _ => 0
                };
            });

            return result;
        }

        private int CompareDatHashVerified(DownloadDecision x, DownloadDecision y)
        {
            if (IsCollectionPackage(x) || IsCollectionPackage(y))
            {
                return 0;
            }

            return CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
                remoteEpisode.Release?.IsDatVerifiedHash == true ? 1 : 0);
        }

        private int ComparePrimaryArchiveRank(DownloadDecision x, DownloadDecision y)
        {
            return CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
            {
                var rank = remoteEpisode.Release?.PrimaryArchiveRank ?? 0;
                return rank > 0 ? int.MaxValue - rank : 0;
            });
        }

        private int CompareNkitScrubbed(DownloadDecision x, DownloadDecision y)
        {
            return CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
                IsNkitRelease(remoteEpisode?.Release) ? 0 : 1);
        }

        internal static bool IsNkitRelease(ReleaseInfo release)
        {
            if (release == null)
            {
                return false;
            }

            return (!string.IsNullOrWhiteSpace(release.Title) && NkitRegex.IsMatch(release.Title)) ||
                   (!string.IsNullOrWhiteSpace(release.DownloadUrl) && NkitRegex.IsMatch(release.DownloadUrl));
        }

        private int CompareEpisodeCount(DownloadDecision x, DownloadDecision y)
        {
            var seasonPackCompare = CompareBy(x.RemoteEpisode,
                y.RemoteEpisode,
                remoteEpisode => remoteEpisode.ParsedEpisodeInfo.FullSeason);

            if (seasonPackCompare != 0)
            {
                return seasonPackCompare;
            }

            if (x.RemoteEpisode.Series.SeriesType == SeriesTypes.Anime &
                y.RemoteEpisode.Series.SeriesType == SeriesTypes.Anime)
            {
                return CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode => remoteEpisode.Episodes.Count);
            }

            return CompareByReverse(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode => remoteEpisode.Episodes.Count);
        }

        private int CompareEpisodeNumber(DownloadDecision x, DownloadDecision y)
        {
            return CompareByReverse(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode => remoteEpisode.Episodes.Select(e => e.GameNumber).MinOrDefault());
        }

        private int ComparePeersIfTorrent(DownloadDecision x, DownloadDecision y)
        {
            // Different protocols should get caught when checking the preferred protocol,
            // since we're dealing with the same series in our comparisons
            if (x.RemoteEpisode.Release.DownloadProtocol != DownloadProtocol.Torrent ||
                y.RemoteEpisode.Release.DownloadProtocol != DownloadProtocol.Torrent)
            {
                return 0;
            }

            return CompareAll(
                CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
                {
                    var seeders = TorrentInfo.GetSeeders(remoteEpisode.Release);

                    return seeders.HasValue && seeders.Value > 0 ? Math.Round(Math.Log10(seeders.Value)) : 0;
                }),
                CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
                {
                    var peers = TorrentInfo.GetPeers(remoteEpisode.Release);

                    return peers.HasValue && peers.Value > 0 ? Math.Round(Math.Log10(peers.Value)) : 0;
                }));
        }

        private int CompareAgeIfUsenet(DownloadDecision x, DownloadDecision y)
        {
            if (x.RemoteEpisode.Release.DownloadProtocol != DownloadProtocol.Usenet ||
                y.RemoteEpisode.Release.DownloadProtocol != DownloadProtocol.Usenet)
            {
                return 0;
            }

            return CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
            {
                var ageHours = remoteEpisode.Release.AgeHours;
                var age = remoteEpisode.Release.Age;

                if (ageHours < 1)
                {
                    return 1000;
                }

                if (ageHours <= 24)
                {
                    return 100;
                }

                if (age <= 7)
                {
                    return 10;
                }

                return Math.Round(Math.Log10(age)) * -1;
            });
        }

        private int CompareSize(DownloadDecision x, DownloadDecision y)
        {
            var sizeCompare = CompareBy(x.RemoteEpisode, y.RemoteEpisode, remoteEpisode =>
            {
                var qualityProfile = remoteEpisode?.Series?.QualityProfile?.Value;
                var releaseSize = remoteEpisode?.Release?.Size ?? 0;

                if (qualityProfile?.Items != null &&
                    qualityProfile.Items.Count > 0 &&
                    remoteEpisode?.ParsedEpisodeInfo?.Quality?.Quality != null)
                {
                    var qualityIndex = qualityProfile.GetIndex(remoteEpisode.ParsedEpisodeInfo.Quality.Quality, true);
                    if (qualityIndex.Index >= 0 && qualityIndex.Index < qualityProfile.Items.Count)
                    {
                        var qualityOrGroup = qualityProfile.Items[qualityIndex.Index];
                        var item = qualityOrGroup?.Quality == null &&
                                   qualityOrGroup?.Items != null &&
                                   qualityIndex.GroupIndex >= 0 &&
                                   qualityIndex.GroupIndex < qualityOrGroup.Items.Count
                            ? qualityOrGroup.Items[qualityIndex.GroupIndex]
                            : qualityOrGroup;

                        var preferredSize = item?.PreferredSize;
                        var runtime = GetRuntime(remoteEpisode);

                        // If no value for preferred it means unlimited so fallback to sort largest is best
                        if (preferredSize.HasValue && runtime > 0)
                        {
                            var preferredReleaseSize = runtime * preferredSize.Value.Megabytes();

                            // Calculate closest to the preferred size
                            return Math.Abs((releaseSize - preferredReleaseSize).Round(200.Megabytes())) * (-1);
                        }
                    }
                }

                return releaseSize.Round(200.Megabytes());
            });

            return sizeCompare;
        }

        private static int GetRuntime(RemoteGame remoteEpisode)
        {
            return 0;
        }
    }
}
