using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Datastore;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.PlatformStats
{
    public class RegionStatistics : ResultSet
    {
        public int SeriesId { get; set; }
        public int SeasonNumber { get; set; }
        public int RegionNumber { get => SeasonNumber; set => SeasonNumber = value; }
        public string NextReleaseString { get; set; }
        public string PreviousReleaseString { get; set; }
        public string LastReleasedString { get; set; }
        public int EpisodeFileCount { get; set; }
        public int RomFileCount { get => EpisodeFileCount; set => EpisodeFileCount = value; }
        public int EpisodeCount { get; set; }
        public int GameCount { get => EpisodeCount; set => EpisodeCount = value; }
        public int AvailableEpisodeCount { get; set; }
        public int AvailableGameCount { get => AvailableEpisodeCount; set => AvailableEpisodeCount = value; }
        public int TotalEpisodeCount { get; set; }
        public int TotalGameCount { get => TotalEpisodeCount; set => TotalEpisodeCount = value; }
        public int MonitoredEpisodeCount { get; set; }
        public int MonitoredGameCount { get => MonitoredEpisodeCount; set => MonitoredEpisodeCount = value; }
        public long SizeOnDisk { get; set; }
        public string ReleaseGroupsString { get; set; }
        public string ReleaseTypesString { get; set; }
        public string EpisodeFileQualitiesString { get; set; }
        public string RomFileQualitiesString { get => EpisodeFileQualitiesString; set => EpisodeFileQualitiesString = value; }

        public DateTime? NextRelease
        {
            get
            {
                DateTime nextRelease;

                try
                {
                    if (!DateTime.TryParse(NextReleaseString, DateTimeFormatInfo.InvariantInfo, DateTimeStyles.AssumeUniversal, out nextRelease) || nextRelease.Year < 1970)
                    {
                        return null;
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    // GHI 3518: Can throw on mono (6.x?) despite being a Try*
                    return null;
                }

                return nextRelease;
            }
        }

        public DateTime? PreviousRelease
        {
            get
            {
                DateTime previousRelease;

                try
                {
                    if (!DateTime.TryParse(PreviousReleaseString, DateTimeFormatInfo.InvariantInfo, DateTimeStyles.AssumeUniversal, out previousRelease) || previousRelease.Year < 1970)
                    {
                        return null;
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    // GHI 3518: Can throw on mono (6.x?) despite being a Try*
                    return null;
                }

                return previousRelease;
            }
        }

        public DateTime? LastReleased
        {
            get
            {
                DateTime lastReleased;

                try
                {
                    if (!DateTime.TryParse(LastReleasedString, DateTimeFormatInfo.InvariantInfo, DateTimeStyles.AssumeUniversal, out lastReleased))
                    {
                        return null;
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    // GHI 3518: Can throw on mono (6.x?) despite being a Try*
                    return null;
                }

                return lastReleased;
            }
        }

        public List<string> ReleaseGroups
        {
            get
            {
                var releasegroups = new List<string>();

                if (ReleaseGroupsString.IsNotNullOrWhiteSpace())
                {
                    releasegroups = ReleaseGroupsString
                        .Split('|')
                        .Distinct()
                        .Where(rg => rg.IsNotNullOrWhiteSpace())
                        .OrderBy(rg => rg)
                        .ToList();
                }

                return releasegroups;
            }
        }

        public List<ReleaseType> ReleaseTypes
        {
            get
            {
                if (ReleaseTypesString.IsNullOrWhiteSpace())
                {
                    return [];
                }

                return ReleaseTypesString
                    .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(int.Parse)
                    .Distinct()
                    .Where(type => Enum.IsDefined(typeof(ReleaseType), type))
                    .Select(type => (ReleaseType)type)
                    .ToList();
            }
        }

        public List<Quality> EpisodeFileQualities
        {
            get
            {
                if (EpisodeFileQualitiesString.IsNullOrWhiteSpace())
                {
                    return new List<Quality>();
                }

                return EpisodeFileQualitiesString
                    .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(int.Parse)
                    .Distinct()
                    .Select(Quality.FindById)
                    .ToList();
            }
        }
    }

    public class SeasonStatistics : RegionStatistics
    {
    }
}
