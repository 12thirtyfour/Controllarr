using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.Platforms;
using Sonarr.Http.REST;

namespace Sonarr.Api.V3.Platforms
{
    public class PlatformResource : RestResource
    {
        // Todo: Sorters should be done completely on the client
        // Todo: Is there an easy way to keep IgnoreArticlesWhenSorting in sync between, Series, History, Missing?
        // Todo: We should get the entire QualityProfile instead of ID and Name separately

        // View Only
        public string Title { get; set; }
        public List<AlternateTitleResource> AlternateTitles { get; set; }
        public string SortTitle { get; set; }

        // V3: replace with Ended
        public SeriesStatusType Status { get; set; }

        public bool Ended => Status == SeriesStatusType.Ended;

        public string ProfileName { get; set; }
        public string Overview { get; set; }
        public DateTime? NextAiring { get; set; }
        public DateTime? PreviousAiring { get; set; }
        public string Network { get; set; }
        public List<MediaCover> Images { get; set; }
        public Language Language { get; set; }
        public Language OriginalLanguage { get; set; }
        public string RemotePoster { get; set; }
        public string SeasonType { get; set; }
        public List<SeasonResource> Seasons { get; set; }
        public List<SeasonTypeResource> SeasonTypes { get; set; }
        public List<PlatformTranslationResource> Translations { get; set; }
        public int Year { get; set; }

        // View & Edit
        public string Path { get; set; }
        public string PendingPath { get; set; }
        public int QualityProfileId { get; set; }

        // Editing Only
        public bool SeasonFolder { get; set; }
        public bool RegionFolder { get => SeasonFolder; set => SeasonFolder = value; }
        public DateTime? NextRelease { get => NextAiring; set => NextAiring = value; }
        public DateTime? PreviousRelease { get => PreviousAiring; set => PreviousAiring = value; }
        public List<SeasonResource> Regions { get => Seasons; set => Seasons = value; }
        public bool Monitored { get; set; }
        public NewItemMonitorTypes MonitorNewItems { get; set; }

        public NzbDrone.Core.Games.CollectionStrategy CollectionStrategy { get; set; }
        public NzbDrone.Core.Games.RevisionPreference RevisionPreference { get; set; }
        public string PinnedVersion { get; set; }
        public string PreferredArchiveFormat { get; set; }
        public bool PreferEncryptedRoms { get; set; }
        public NzbDrone.Core.Games.EncryptionPreference EncryptionPreference { get; set; }

        public bool UseSceneNumbering { get; set; }
        public int Runtime { get; set; }
        public int TvdbId { get; set; }
        public int TvRageId { get; set; }
        public int TvMazeId { get; set; }
        public int TmdbId { get; set; }
        public DateTime? FirstAired { get; set; }
        public DateTime? LastAired { get; set; }
        public SeriesTypes SeriesType { get; set; }
        public string CleanTitle { get; set; }
        public string OriginalTitle { get; set; }
        public string CleanOriginalTitle { get; set; }
        public string ImdbId { get; set; }
        public string TitleSlug { get; set; }
        public string RootFolderPath { get; set; }
        public string Folder { get; set; }
        public List<SeriesFolderResource> Folders { get; set; }
        public string Certification { get; set; }
        public List<string> Genres { get; set; }
        public HashSet<int> Tags { get; set; }
        public DateTime Added { get; set; }
        public AddPlatformOptions AddOptions { get; set; }
        public Ratings Ratings { get; set; }

        public SeriesStatisticsResource Statistics { get; set; }

        public List<string> VerificationDatabases { get; set; }
        public List<string> VerificationMethods { get; set; }

        public bool? EpisodesChanged { get; set; }

        [Obsolete("Deprecated")]
        public int LanguageProfileId  => 1;
    }

    public class SeriesResource : PlatformResource
    {
    }

    public static class PlatformResourceMapper
    {
        public static SeriesResource ToResource(this NzbDrone.Core.Platforms.Platform model, bool includeSeasonImages = false)
        {
            if (model == null)
            {
                return null;
            }

            var verification = NzbDrone.Core.MetadataSource.Game.GameCatalogProxy.GetPlatformVerificationInfo(
                model.TvdbId,
                model.TitleSlug,
                model.Title,
                model.EncryptionPreference);

            return new SeriesResource
                   {
                       Id = model.Id,

                       Title = model.Title,

                       // AlternateTitles
                       SortTitle = model.SortTitle,

                       // TotalEpisodeCount
                       // EpisodeCount
                       // EpisodeFileCount
                       // SizeOnDisk
                       Status = model.Status,
                       Overview = string.IsNullOrWhiteSpace(model.Overview) || model.Overview.Contains(" hardware platform (", StringComparison.OrdinalIgnoreCase)
                           ? (NzbDrone.Core.MetadataSource.Game.GameCatalogProxy.GetPlatformOverview(model.TitleSlug, model.TvdbId) ?? model.Overview)
                           : model.Overview,

                       // NextAiring
                       // PreviousAiring
                       Network = model.Network,

                       // JsonClone
                       Images = model.Images.JsonClone(),

                       SeasonType = model.SeasonType,
                       Seasons = model.Seasons.ToResource(includeSeasonImages),
                       SeasonTypes = model.SeasonTypes.ToResource(),
                       Year = model.Year,
                       OriginalLanguage = model.OriginalLanguage,

                       Path = model.Path,
                       PendingPath = model.PendingPath,
                       QualityProfileId = model.QualityProfileId,

                       SeasonFolder = model.SeasonFolder,
                       Monitored = model.Monitored,
                       MonitorNewItems = model.MonitorNewItems,
                       CollectionStrategy = model.CollectionStrategy,
                       RevisionPreference = model.RevisionPreference,
                       PinnedVersion = model.PinnedVersion,
                       PreferredArchiveFormat = model.PreferredArchiveFormat,
                       PreferEncryptedRoms = model.PreferEncryptedRoms,
                       EncryptionPreference = model.EncryptionPreference,

                       UseSceneNumbering = model.UseSceneNumbering,
                       Runtime = model.Runtime,
                       TvdbId = model.TvdbId,
                       TvRageId = model.TvRageId,
                       TvMazeId = model.TvMazeId,
                       TmdbId = model.TmdbId,
                       FirstAired = model.FirstAired,
                       LastAired = model.LastAired,
                       SeriesType = model.SeriesType,
                       CleanTitle = model.CleanTitle,
                       OriginalTitle = model.OriginalTitle,
                       CleanOriginalTitle = model.CleanOriginalTitle,
                       Translations = model.Translations?.ToResource() ?? new List<PlatformTranslationResource>(),
                       ImdbId = model.ImdbId,
                       TitleSlug = model.TitleSlug,

                       // Root folder path needs to be calculated from the series path
                       // RootFolderPath = model.RootFolderPath,

                       Certification = model.Certification,
                       Genres = model.Genres,
                       Tags = model.Tags,
                       Added = model.Added,
                       AddOptions = model.AddOptions,
                       Ratings = model.Ratings,
                       Language = model.Language,
                       VerificationDatabases = verification.Databases,
                       VerificationMethods = verification.Methods
                   };
        }

        public static NzbDrone.Core.Platforms.Platform ToModel(this SeriesResource resource)
        {
            if (resource == null)
            {
                return null;
            }

            return new NzbDrone.Core.Platforms.Platform
                   {
                       Id = resource.Id,

                       Title = resource.Title,

                       // AlternateTitles
                       SortTitle = resource.SortTitle,

                       // TotalEpisodeCount
                       // EpisodeCount
                       // EpisodeFileCount
                       // SizeOnDisk
                       Status = resource.Status,
                       Overview = resource.Overview,

                       // NextAiring
                       // PreviousAiring
                       Network = resource.Network,
                       Images = resource.Images,

                       SeasonType = resource.SeasonType ?? SeasonType.Official,
                       Seasons = resource.Seasons?.ToModel() ?? new List<Region>(),
                       SeasonTypes = resource.SeasonTypes?.ToModel() ?? new List<SeasonType>(),
                       Translations = resource.Translations?.ToModel() ?? new List<PlatformTranslation>(),
                       Year = resource.Year,
                       OriginalLanguage = resource.OriginalLanguage,

                       Path = resource.Path,
                       QualityProfileId = resource.QualityProfileId,

                       SeasonFolder = resource.SeasonFolder,
                       Monitored = resource.Monitored,
                       MonitorNewItems = resource.MonitorNewItems,
                       CollectionStrategy = resource.CollectionStrategy,
                       RevisionPreference = resource.RevisionPreference,
                       PinnedVersion = resource.PinnedVersion,
                       PreferredArchiveFormat = resource.PreferredArchiveFormat ?? resource.Certification,
                       UseSceneNumbering = resource.UseSceneNumbering,
                       PreferEncryptedRoms = resource.PreferEncryptedRoms || resource.UseSceneNumbering,
                       EncryptionPreference = resource.EncryptionPreference != NzbDrone.Core.Games.EncryptionPreference.NotEncrypted
                           ? resource.EncryptionPreference
                           : (resource.PreferEncryptedRoms || resource.UseSceneNumbering
                               ? NzbDrone.Core.Games.EncryptionPreference.Encrypted
                               : NzbDrone.Core.Games.EncryptionPreference.NotEncrypted),

                       Runtime = resource.Runtime,
                       TvdbId = resource.TvdbId,
                       TvRageId = resource.TvRageId,
                       TvMazeId = resource.TvMazeId,
                       TmdbId = resource.TmdbId,
                       FirstAired = resource.FirstAired,
                       SeriesType = resource.SeriesType,
                       CleanTitle = resource.CleanTitle,
                       OriginalTitle = resource.OriginalTitle,
                       CleanOriginalTitle = resource.CleanOriginalTitle,
                       ImdbId = resource.ImdbId,
                       TitleSlug = resource.TitleSlug,
                       RootFolderPath = resource.RootFolderPath,
                       Certification = resource.PreferredArchiveFormat ?? resource.Certification,
                       Genres = resource.Genres,
                       Tags = resource.Tags,
                       Added = resource.Added,
                       AddOptions = resource.AddOptions,
                       Ratings = resource.Ratings,
                       Language = resource.Language ?? Language.English
                   };
        }

        public static NzbDrone.Core.Platforms.Platform ToModel(this SeriesResource resource, NzbDrone.Core.Platforms.Platform series)
        {
            var updatedSeries = resource.ToModel();

            series.ApplyChanges(updatedSeries);

            return series;
        }

        public static List<SeriesResource> ToResource(this IEnumerable<NzbDrone.Core.Platforms.Platform> series, bool includeSeasonImages = false)
        {
            return series.Select(s => ToResource(s, includeSeasonImages)).ToList();
        }

        public static List<NzbDrone.Core.Platforms.Platform> ToModel(this IEnumerable<SeriesResource> resources)
        {
            return resources.Select(ToModel).ToList();
        }
    }
}
