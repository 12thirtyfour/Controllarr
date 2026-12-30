using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Blocklisting;
using Controllarr.Core.Datastore;
using Controllarr.Core.History;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Qualities
{
    [TestFixture]
    public class QualityProfileRankIntegrationFixture : DbTest
    {
        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IQualityProfileRepository>(Mocker.Resolve<QualityProfileRepository>());
            Mocker.SetConstant<IQualityProfileRankRepository>(Mocker.Resolve<QualityProfileRankRepository>());
            Mocker.SetConstant<IQualityProfileRankService>(Mocker.Resolve<QualityProfileRankService>());
            Mocker.SetConstant<IQualityProfileService>(Mocker.Resolve<QualityProfileService>());
        }

        [Test]
        public void quality_sort_orders_history_across_two_profiles_by_normalized_score()
        {
            var profileA = AddProfile("A", Quality.UnverifiedRaw, Quality.BetaProto, Quality.UnverifiedRaw);
            var profileB = AddProfile("B", Quality.NoIntroVerified, Quality.BetaProto, Quality.UnverifiedRaw, Quality.VerifiedGoodDump, Quality.NoIntroVerified);

            var seriesA = AddSeries("a", profileA.Id);
            var seriesB = AddSeries("b", profileB.Id);

            var episodeA = AddEpisode(seriesA.Id, 1, 1);
            var episodeB1 = AddEpisode(seriesB.Id, 1, 1);
            var episodeB2 = AddEpisode(seriesB.Id, 1, 2);

            Mocker.SetConstant<IHistoryRepository>(Mocker.Resolve<HistoryRepository>());

            InsertHistory(seriesA.Id, episodeA.Id, Quality.UnverifiedRaw);
            InsertHistory(seriesB.Id, episodeB1.Id, Quality.UnverifiedRaw);
            InsertHistory(seriesB.Id, episodeB2.Id, Quality.NoIntroVerified);

            var spec = new PagingSpec<GameHistory>
            {
                Page = 1,
                PageSize = 10,
                SortKey = "quality",
                SortDirection = SortDirection.Ascending
            };

            var result = Mocker.Resolve<IHistoryRepository>().GetPaged(spec, null, null);

            var rows = result.Records
                .Select(r => (seriesId: r.PlatformId, qualityId: r.Quality.Quality.Id))
                .ToList();

            rows.Should().HaveCount(3);
            rows[0].Should().Be((seriesB.Id, Quality.UnverifiedRaw.Id));
            rows.Skip(1).Should().Contain((seriesA.Id, Quality.UnverifiedRaw.Id));
            rows.Skip(1).Should().Contain((seriesB.Id, Quality.NoIntroVerified.Id));
        }

        [Test]
        public void quality_sort_orders_blocklist_across_two_profiles_by_normalized_score()
        {
            var profileA = AddProfile("A", Quality.UnverifiedRaw, Quality.BetaProto, Quality.UnverifiedRaw);
            var profileB = AddProfile("B", Quality.NoIntroVerified, Quality.BetaProto, Quality.UnverifiedRaw, Quality.VerifiedGoodDump, Quality.NoIntroVerified);

            var seriesA = AddSeries("a", profileA.Id);
            var seriesB = AddSeries("b", profileB.Id);

            InsertBlocklist(seriesA.Id, Quality.UnverifiedRaw);
            InsertBlocklist(seriesB.Id, Quality.UnverifiedRaw);
            InsertBlocklist(seriesB.Id, Quality.NoIntroVerified);

            var spec = new PagingSpec<Blocklist>
            {
                Page = 1,
                PageSize = 10,
                SortKey = "quality",
                SortDirection = SortDirection.Ascending
            };

            var result = Mocker.Resolve<BlocklistRepository>().GetPaged(spec);

            var rows = result.Records
                .Select(b => (seriesId: b.PlatformId, qualityId: b.Quality.Quality.Id))
                .ToList();

            rows.Should().HaveCount(3);
            rows[0].Should().Be((seriesB.Id, Quality.UnverifiedRaw.Id));
            rows.Skip(1).Should().Contain((seriesA.Id, Quality.UnverifiedRaw.Id));
            rows.Skip(1).Should().Contain((seriesB.Id, Quality.NoIntroVerified.Id));
        }

        [Test]
        public void quality_sort_orders_cutoff_unmet_by_normalized_score()
        {
            var profile = AddProfile("A", Quality.NoIntroVerified, Quality.BetaProto, Quality.UnverifiedRaw, Quality.VerifiedGoodDump, Quality.NoIntroVerified);
            var series = AddSeries("a", profile.Id);

            var sdFile = InsertEpisodeFile(Quality.BetaProto);
            var hdFile = InsertEpisodeFile(Quality.UnverifiedRaw);
            var webFile = InsertEpisodeFile(Quality.VerifiedGoodDump);

            AddEpisode(series.Id, 1, 1, sdFile.Id);
            AddEpisode(series.Id, 1, 2, hdFile.Id);
            AddEpisode(series.Id, 1, 3, webFile.Id);

            var qualitiesBelowCutoff = new List<QualitiesBelowCutoff>
            {
                new(profile.Id, new[] { Quality.BetaProto.Id, Quality.UnverifiedRaw.Id, Quality.VerifiedGoodDump.Id })
            };

            var spec = new PagingSpec<Game>
            {
                Page = 1,
                PageSize = 10,
                SortKey = "quality",
                SortDirection = SortDirection.Ascending
            };

            var result = Mocker.Resolve<EpisodeRepository>().EpisodesWhereCutoffUnmet(spec, qualitiesBelowCutoff, false);

            result.Records.Select(e => e.RomFileId)
                  .Should().Equal(sdFile.Id, hdFile.Id, webFile.Id);
        }

        private QualityProfile AddProfile(string name, Quality cutoff, params Quality[] qualities)
        {
            var profile = new QualityProfile
            {
                Name = name,
                Cutoff = cutoff.Id,
                Items = qualities.Select(q => new QualityProfileQualityItem { Quality = q, Allowed = true }).ToList()
            };

            Mocker.Resolve<IQualityProfileService>().Add(profile);

            return profile;
        }

        private Platform AddSeries(string slug, int profileId)
        {
            var series = new Platform
            {
                Title = slug,
                CleanTitle = slug,
                SortTitle = slug,
                TitleSlug = slug,
                Path = $"/series/{slug}",
                CatalogId = RandomNumber,
                QualityProfileId = profileId
            };

            series.Id = Db.Insert(series).Id;

            return series;
        }

        private Game AddEpisode(int seriesId, int seasonNumber, int episodeNumber, int episodeFileId = 0)
        {
            var episode = new Game
            {
                PlatformId = seriesId,
                RegionNumber = seasonNumber,
                GameNumber = episodeNumber,
                Title = $"s{seasonNumber}e{episodeNumber}",
                RomFileId = episodeFileId,
                Monitored = true,
                ReleaseDateUtc = DateTime.UtcNow.AddDays(-1)
            };

            episode.Id = Db.Insert(episode).Id;

            return episode;
        }

        private RomFile InsertEpisodeFile(Quality quality)
        {
            return Mocker.Resolve<MediaFileRepository>().Insert(new RomFile
            {
                RelativePath = $"file-{quality.Id}",
                Quality = new QualityModel(quality),
                Languages = new List<Language> { Language.English }
            });
        }

        private void InsertHistory(int seriesId, int episodeId, Quality quality)
        {
            Mocker.Resolve<IHistoryRepository>().Insert(new GameHistory
            {
                PlatformId = seriesId,
                GameId = episodeId,
                SourceTitle = "test",
                Date = DateTime.UtcNow,
                Quality = new QualityModel(quality),
                EventType = GameHistoryEventType.Grabbed,
                Languages = new List<Language> { Language.English }
            });
        }

        private void InsertBlocklist(int seriesId, Quality quality)
        {
            Mocker.Resolve<BlocklistRepository>().Insert(new Blocklist
            {
                PlatformId = seriesId,
                GameIds = new List<int>(),
                SourceTitle = "test",
                Quality = new QualityModel(quality),
                Date = DateTime.UtcNow,
                Languages = new List<Language> { Language.English }
            });
        }
    }
}
