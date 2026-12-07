using System.Collections.Generic;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.CustomFormats;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class CollectionPackUpgradeAllowedFixture : CoreTest<UpgradeAllowedSpecification>
    {
        [Test]
        public void should_accept_full_platform_collection_pack_with_missing_games_when_profile_disables_upgrades()
        {
            CustomFormatsTestHelpers.GivenCustomFormats();

            var existingFile = new EpisodeFile
            {
                Quality = new QualityModel(Quality.NoIntroVerified),
                Languages = new List<Language> { Language.English }
            };

            var series = Builder<Series>.CreateNew()
                .With(s => s.QualityProfile = new QualityProfile
                {
                    Cutoff = Quality.NoIntroVerified.Id,
                    Items = Qualities.QualityFixture.GetDefaultQualities(),
                    UpgradeAllowed = false,
                    FormatItems = CustomFormatsTestHelpers.GetSampleFormatItems("None"),
                    MinFormatScore = 0
                })
                .Build();

            var remoteEpisode = new RemoteEpisode
            {
                Series = series,
                ParsedEpisodeInfo = new ParsedEpisodeInfo
                {
                    FullSeason = true,
                    Quality = new QualityModel(Quality.NoIntroVerified)
                },
                ParsedRomInfo = new ParsedRomInfo { IsFullSetArchive = true },
                Episodes = new List<Episode>
                {
                    new Episode { EpisodeFileId = 1, EpisodeFile = existingFile },
                    new Episode { EpisodeFileId = 0, EpisodeFile = null }
                },
                CustomFormats = new List<CustomFormat>()
            };

            Mocker.GetMock<ICustomFormatCalculationService>()
                  .Setup(s => s.ParseCustomFormat(It.IsAny<EpisodeFile>(), It.IsAny<Series>()))
                  .Returns(new List<CustomFormat>());

            Subject.IsSatisfiedBy(remoteEpisode, new ReleaseDecisionInformation()).Accepted.Should().BeTrue();
        }
    }
}
