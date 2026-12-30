using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Configuration;
using Controllarr.Core.Datastore;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.GameImport.Specifications;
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

namespace Controllarr.Core.Test.MediaFiles.EpisodeImport.Specifications
{
    [TestFixture]
    public class UpgradeSpecificationFixture : CoreTest<UpgradeSpecification>
    {
        private Platform _series;
        private LocalGame _localEpisode;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateNew()
                                     .With(s => s.SeriesType = SeriesTypes.Standard)
                                     .With(e => e.QualityProfile = new QualityProfile
                                        {
                                            Items = Qualities.QualityFixture.GetDefaultQualities(),
                                        })
                                     .Build();

            _localEpisode = new LocalGame
                                {
                                    Path = @"C:\Test\30 Rock\30.rock.s01e01.avi",
                                    Quality = new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)),
                                    Languages = new List<Language> { Language.Spanish },
                                    Series = _series
                                };
        }

        [Test]
        public void should_return_true_if_no_existing_episodeFile()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 0)
                                                     .With(e => e.RomFile = null)
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_no_existing_episodeFile_for_multi_episodes()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.RomFileId = 0)
                                                     .With(e => e.RomFile = null)
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_upgrade_for_existing_episodeFile()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.BetaProto, new Revision(version: 1)),
                                                                                    Languages = new List<Language> { Language.Spanish }
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_language_upgrade_for_existing_episodeFile_and_quality_is_same()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)),
                                                                                    Languages = new List<Language> { Language.English }
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_language_upgrade_for_existing_episodeFile_and_quality_is_worse()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)),
                                                                                    Languages = new List<Language> { Language.English }
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_upgrade_for_existing_episodeFile_for_multi_episodes()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.BetaProto, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_language_upgrade_for_existing_episodeFile_for_multi_episodes_and_quality_is_same()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)),
                                                                                    Languages = new List<Language> { Language.English }
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_language_upgrade_for_existing_episodeFile_for_multi_episodes_and_quality_is_worse()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)),
                                                                                    Languages = new List<Language> { Language.English }
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_not_an_upgrade_for_existing_episodeFile()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_not_an_upgrade_for_existing_episodeFile_for_multi_episodes()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_not_an_upgrade_for_one_existing_episodeFile_for_multi_episode()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(2)
                                                     .TheFirst(1)
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.BetaProto, new Revision(version: 1))
                                                                                }))
                                                     .TheNext(1)
                                                     .With(e => e.RomFileId = 2)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                                                new RomFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_not_a_revision_upgrade_and_prefers_propers()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                         new RomFile
                                                         {
                                                             Quality = new QualityModel(Quality.UnverifiedRaw, new Revision(version: 2)),
                                                             Languages = new List<Language> { Language.Spanish }
                                                         }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_it_is_a_preferred_word_downgrade_and_language_downgrade_and_a_quality_upgrade()
        {
            _localEpisode.Quality = new QualityModel(Quality.VerifiedRedump);

            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                         new RomFile
                                                         {
                                                             Quality = new QualityModel(Quality.NoIntroVerified),
                                                             Languages = new List<Language> { Language.French }
                                                         }))
                                                     .Build()
                                                     .ToList();

            _localEpisode.FileEpisodeInfo = Builder<ParsedGameInfo>.CreateNew().Build();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_it_is_a_preferred_word_downgrade_but_a_language_upgrade()
        {
            _localEpisode.Quality = new QualityModel(Quality.NoIntroVerified);

            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                         new RomFile
                                                         {
                                                             Quality = new QualityModel(Quality.NoIntroVerified),
                                                             Languages = new List<Language> { Language.English }
                                                         }))
                                                     .Build()
                                                     .ToList();

            _localEpisode.FileEpisodeInfo = Builder<ParsedGameInfo>.CreateNew().Build();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_it_is_a_preferred_word_upgrade()
        {
            _localEpisode.Quality = new QualityModel(Quality.NoIntroVerified);

            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                         new RomFile
                                                         {
                                                             Quality = new QualityModel(Quality.NoIntroVerified)
                                                         }))
                                                     .Build()
                                                     .ToList();

            _localEpisode.FileEpisodeInfo = Builder<ParsedGameInfo>.CreateNew().Build();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_it_has_an_equal_preferred_word_score()
        {
            _localEpisode.Quality = new QualityModel(Quality.NoIntroVerified);

            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(
                                                         new RomFile
                                                         {
                                                             Quality = new QualityModel(Quality.NoIntroVerified)
                                                         }))
                                                     .Build()
                                                     .ToList();

            _localEpisode.FileEpisodeInfo = Builder<ParsedGameInfo>.CreateNew().Build();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_episode_file_is_null()
        {
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.RomFileId = 1)
                                                     .With(e => e.RomFile = new LazyLoaded<RomFile>(null))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_when_rom_hash_matches_existing_file_with_equal_quality_and_format_score()
        {
            var episodeFile = new RomFile
            {
                RelativePath = "EUR/Gex 3 - Deep Cover Gecko.zip",
                Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)),
                ReleaseHash = "AABBCCDD11223344"
            };

            _localEpisode.Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1));
            _localEpisode.RomHashes = new Dictionary<string, string>
            {
                ["SHA-1"] = "aabbccdd11223344"
            };
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(e => e.RomFileId = 1)
                .With(e => e.RomFile = new LazyLoaded<RomFile>(episodeFile))
                .Build()
                .ToList();

            var result = Subject.IsSatisfiedBy(_localEpisode, null);
            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(ImportRejectionReason.DuplicateLibraryHash);
        }

        [Test]
        public void should_reject_when_chd_hash_matches_existing_file_with_equal_quality_and_format_score()
        {
            var episodeFile = new RomFile
            {
                RelativePath = "USA/Sonic Adventure.chd",
                Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)),
                ChdHash = "11223344556677889900AABBCCDDEEFF00112233"
            };

            _localEpisode.Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1));
            _localEpisode.RomHashes = new Dictionary<string, string>
            {
                ["CHD-SHA1"] = "11223344556677889900aabbccddeeff00112233"
            };
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(e => e.RomFileId = 1)
                .With(e => e.RomFile = new LazyLoaded<RomFile>(episodeFile))
                .Build()
                .ToList();

            var result = Subject.IsSatisfiedBy(_localEpisode, null);
            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(ImportRejectionReason.DuplicateLibraryHash);
        }

        [Test]
        public void should_allow_quality_upgrade_even_when_rom_hash_matches_existing_file()
        {
            var episodeFile = new RomFile
            {
                RelativePath = "USA/Chrono Trigger.sfc",
                Quality = new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)),
                ReleaseHash = "2D206BF7"
            };

            _localEpisode.Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1));
            _localEpisode.RomHashes = new Dictionary<string, string>
            {
                ["CRC32"] = "2d206bf7"
            };
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(e => e.RomFileId = 1)
                .With(e => e.RomFile = new LazyLoaded<RomFile>(episodeFile))
                .Build()
                .ToList();

            var result = Subject.IsSatisfiedBy(_localEpisode, null);
            result.Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_equal_quality_and_format_score_for_existing_library_file_during_disk_scan()
        {
            var episodeFile = new RomFile
            {
                RelativePath = "EUR/Gex 3 - Deep Cover Gecko.zip",
                Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1))
            };

            _localEpisode.ExistingFile = true;
            _localEpisode.Quality = new QualityModel(Quality.NoIntroVerified, new Revision(version: 1));
            _localEpisode.Episodes = Builder<Game>.CreateListOfSize(1)
                .All()
                .With(e => e.RomFileId = 1)
                .With(e => e.RomFile = new LazyLoaded<RomFile>(episodeFile))
                .Build()
                .ToList();

            var result = Subject.IsSatisfiedBy(_localEpisode, null);
            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(ImportRejectionReason.NotQualityUpgrade);
        }
    }
}
