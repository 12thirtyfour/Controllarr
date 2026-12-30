using System;
using System.Collections.Generic;
using Controllarr.Common.Serializer;
using Controllarr.Core.Configuration;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]

    public class UpgradeDiskSpecificationFixture : CoreTest<UpgradeDiskSpecification>
    {
        private UpgradeDiskSpecification _upgradeDisk;

        private RemoteGame _parseResultMulti;
        private RemoteGame _parseResultSingle;
        private RomFile _firstFile;
        private RomFile _secondFile;

        [SetUp]
        public void Setup()
        {
            Mocker.Resolve<UpgradableSpecification>();
            _upgradeDisk = Mocker.Resolve<UpgradeDiskSpecification>();

            _firstFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 2)), DateAdded = DateTime.Now, Languages = new List<Language> { Language.English } };
            _secondFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 2)), DateAdded = DateTime.Now, Languages = new List<Language> { Language.English } };

            var singleEpisodeList = new List<Game> { new Game { RomFile = _firstFile, RomFileId = 1 }, new Game { RomFile = null } };
            var doubleEpisodeList = new List<Game> { new Game { RomFile = _firstFile, RomFileId = 1 }, new Game { RomFile = _secondFile, RomFileId = 1 }, new Game { RomFile = null } };

            var fakeSeries = Builder<Platform>.CreateNew()
                .With(c => c.QualityProfile = new QualityProfile
                {
                    UpgradeAllowed = true,
                    Cutoff = Quality.NoIntroVerified.Id,
                    Items = Qualities.QualityFixture.GetDefaultQualities()
                })
                .Build();

            _parseResultMulti = new RemoteGame
            {
                Series = fakeSeries,
                ParsedEpisodeInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.TranslationPatch, new Revision(version: 2)), Languages = new List<Language> { Language.English } },
                Episodes = doubleEpisodeList
            };

            _parseResultSingle = new RemoteGame
            {
                Series = fakeSeries,
                ParsedEpisodeInfo = new ParsedGameInfo { Quality = new QualityModel(Quality.TranslationPatch, new Revision(version: 2)), Languages = new List<Language> { Language.English } },
                Episodes = singleEpisodeList
            };
        }

        private void GivenProfile(QualityProfile profile)
        {
            _parseResultMulti.Series.QualityProfile = profile;
            _parseResultSingle.Series.QualityProfile = profile;

            Console.WriteLine(profile.ToJson());
        }

        private void GivenFileQuality(QualityModel quality)
        {
            _firstFile.Quality = quality;
            _secondFile.Quality = quality;
        }

        private void GivenNewQuality(QualityModel quality)
        {
            _parseResultMulti.ParsedEpisodeInfo.Quality = quality;
            _parseResultSingle.ParsedEpisodeInfo.Quality = quality;
        }

        private void WithFirstFileUpgradable()
        {
            _firstFile.Quality = new QualityModel(Quality.BetaProto);
        }

        private void WithSecondFileUpgradable()
        {
            _secondFile.Quality = new QualityModel(Quality.BetaProto);
        }

        [Test]
        public void should_return_true_if_episode_has_no_existing_file()
        {
            _parseResultSingle.Episodes.ForEach(c => c.RomFileId = 0);
            _upgradeDisk.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_single_episode_doesnt_exist_on_disk()
        {
            _parseResultSingle.Episodes = new List<Game>();

            _upgradeDisk.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_single_game_when_already_imported_on_disk()
        {
            WithFirstFileUpgradable();
            _upgradeDisk.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_multi_game_release_when_games_are_already_imported()
        {
            WithFirstFileUpgradable();
            WithSecondFileUpgradable();
            _upgradeDisk.IsSatisfiedBy(_parseResultMulti, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_be_not_upgradable_if_both_episodes_are_not_upgradable()
        {
            _upgradeDisk.IsSatisfiedBy(_parseResultMulti, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_be_not_upgradable_if_only_first_episodes_is_upgradable()
        {
            WithFirstFileUpgradable();
            _upgradeDisk.IsSatisfiedBy(_parseResultMulti, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_be_not_upgradable_if_only_second_episodes_is_upgradable()
        {
            WithSecondFileUpgradable();
            _upgradeDisk.IsSatisfiedBy(_parseResultMulti, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_not_be_upgradable_if_qualities_are_the_same()
        {
            _firstFile.Quality = new QualityModel(Quality.VerifiedGoodDump);
            _parseResultSingle.ParsedEpisodeInfo.Quality = new QualityModel(Quality.VerifiedGoodDump);
            _upgradeDisk.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_not_be_upgradable_if_revision_downgrade()
        {
            _firstFile.Quality = new QualityModel(Quality.VerifiedGoodDump, new Revision(2));
            _parseResultSingle.ParsedEpisodeInfo.Quality = new QualityModel(Quality.VerifiedGoodDump);
            _upgradeDisk.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_current_episode_is_equal_to_cutoff()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.UnverifiedRaw, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_current_episode_is_greater_than_cutoff()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.NoIntroVerified, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_when_existing_file_is_imported_even_if_proper()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)));
            GivenNewQuality(new QualityModel(Quality.UnverifiedRaw, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_cutoff_is_met_and_quality_is_higher()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.UnverifiedRaw, new Revision(version: 2)));
            GivenNewQuality(new QualityModel(Quality.NoIntroVerified, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_quality_cutoff_is_met_and_quality_is_higher_but_language_is_met()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.UnverifiedRaw, new Revision(version: 2)));
            GivenNewQuality(new QualityModel(Quality.NoIntroVerified, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_cutoff_is_met_and_quality_is_higher_and_language_is_higher()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.UnverifiedRaw, new Revision(version: 2)));
            GivenNewQuality(new QualityModel(Quality.NoIntroVerified, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_when_existing_file_is_imported_even_if_new_quality_is_higher()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.BetaProto, new Revision(version: 2)));
            GivenNewQuality(new QualityModel(Quality.NoIntroVerified, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_when_existing_file_is_imported_even_if_cutoff_is_not_met()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.BetaProto, new Revision(version: 2)));
            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_when_existing_file_is_imported_even_if_revision_differs()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            GivenFileQuality(new QualityModel(Quality.VerifiedGoodDump, new Revision(version: 1)));
            GivenNewQuality(new QualityModel(Quality.VerifiedGoodDump, new Revision(version: 2)));

            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_quality_profile_does_not_allow_upgrades_but_cutoff_is_set_to_highest_quality()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.UnverifiedRaw.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = false
            });

            GivenFileQuality(new QualityModel(Quality.VerifiedGoodDump));
            GivenNewQuality(new QualityModel(Quality.NoIntroVerified));

            Subject.IsSatisfiedBy(_parseResultSingle, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_season_pack_when_mode_is_all_and_not_all_are_upgradable()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.NoIntroVerified.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.SeasonPackUpgrade)
                  .Returns(PlatformPackUpgradeType.All);

            _parseResultMulti.ParsedEpisodeInfo.FullSeason = true;
            _parseResultMulti.Episodes = new List<Game>
                                         {
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 1 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified) }, RomFileId = 2 }
                                         };

            _parseResultMulti.ParsedEpisodeInfo.Quality = new QualityModel(Quality.NoIntroVerified);

            var result = Subject.IsSatisfiedBy(_parseResultMulti, new());

            result.Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_for_season_pack_not_meeting_threshold()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.NoIntroVerified.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.SeasonPackUpgrade)
                .Returns(PlatformPackUpgradeType.Threshold);

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.SeasonPackUpgradeThreshold)
                .Returns(90);

            _parseResultMulti.ParsedEpisodeInfo.FullSeason = true;
            _parseResultMulti.Episodes = new List<Game>
                                         {
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 1 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 2 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 3 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 4 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 5 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 6 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 7 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified) }, RomFileId = 8 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified) }, RomFileId = 9 },
                                             new Game { RomFile = null, RomFileId = 0 }
                                         };

            _parseResultMulti.ParsedEpisodeInfo.Quality = new QualityModel(Quality.NoIntroVerified);

            var result = Subject.IsSatisfiedBy(_parseResultMulti, new());

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(DownloadRejectionReason.DiskNotUpgrade);
        }

        [Test]
        public void should_accept_region_pack_when_mode_is_any_and_at_least_one_missing()
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.SeasonPackUpgrade)
                  .Returns(PlatformPackUpgradeType.Any);

            _parseResultMulti.ParsedEpisodeInfo.FullSeason = true;
            _parseResultMulti.Episodes = new List<Game>
                                         {
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified) }, RomFileId = 1 },
                                             new Game { RomFile = null, RomFileId = 0 }
                                         };

            var result = Subject.IsSatisfiedBy(_parseResultMulti, new());

            result.Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_region_pack_when_all_games_are_already_imported()
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.SeasonPackUpgrade)
                  .Returns(PlatformPackUpgradeType.Any);

            _parseResultMulti.ParsedEpisodeInfo.FullSeason = true;
            _parseResultMulti.Episodes = new List<Game>
                                         {
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.BetaProto) }, RomFileId = 1 },
                                             new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified) }, RomFileId = 2 }
                                         };

            var result = Subject.IsSatisfiedBy(_parseResultMulti, new());

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(DownloadRejectionReason.DiskCutoffMet);
        }

        [Test]
        public void should_accept_full_platform_collection_pack_with_missing_games_even_when_mode_is_all()
        {
            GivenProfile(new QualityProfile
            {
                Cutoff = Quality.NoIntroVerified.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true
            });

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.SeasonPackUpgrade)
                  .Returns(PlatformPackUpgradeType.All);

            _parseResultMulti.ParsedEpisodeInfo.FullSeason = true;
            _parseResultMulti.ParsedRomInfo = new ParsedRomInfo { IsFullSetArchive = true };
            _parseResultMulti.Episodes = new List<Game>
            {
                new Game { RomFile = new RomFile { Quality = new QualityModel(Quality.NoIntroVerified) }, RomFileId = 1 },
                new Game { RomFile = null, RomFileId = 0 }
            };

            _parseResultMulti.ParsedEpisodeInfo.Quality = new QualityModel(Quality.NoIntroVerified);

            var result = Subject.IsSatisfiedBy(_parseResultMulti, new());

            result.Accepted.Should().BeTrue();
        }
    }
}
