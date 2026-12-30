using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]

    public class UpgradeSpecificationFixture : CoreTest<UpgradableSpecification>
    {
        public static object[] IsUpgradeTestCases =
        {
            new object[] { Quality.BetaProto, 1, Quality.BetaProto, 2, Quality.BetaProto, UpgradeableRejectReason.None },
            new object[] { Quality.VerifiedGoodDump, 1, Quality.VerifiedGoodDump, 2, Quality.VerifiedGoodDump, UpgradeableRejectReason.None },
            new object[] { Quality.BetaProto, 1, Quality.BetaProto, 1, Quality.BetaProto, UpgradeableRejectReason.BetterQuality },
            new object[] { Quality.VerifiedGoodDump, 1, Quality.UnverifiedRaw, 2, Quality.NoIntroVerified, UpgradeableRejectReason.BetterQuality },
            new object[] { Quality.VerifiedGoodDump, 1, Quality.UnverifiedRaw, 2, Quality.VerifiedGoodDump, UpgradeableRejectReason.BetterQuality },
            new object[] { Quality.VerifiedGoodDump, 1, Quality.VerifiedGoodDump, 1, Quality.VerifiedGoodDump, UpgradeableRejectReason.BetterQuality }
        };

        [Test]
        [TestCaseSource(nameof(IsUpgradeTestCases))]
        public void IsUpgradeTest(Quality current, int currentVersion, Quality newQuality, int newVersion, Quality cutoff, UpgradeableRejectReason expected)
        {
            var profile = new QualityProfile
            {
                UpgradeAllowed = true,
                Items = Qualities.QualityFixture.GetDefaultQualities()
            };

            Subject.IsUpgradable(
                       profile,
                       new QualityModel(current, new Revision(version: currentVersion)),
                       new QualityModel(newQuality, new Revision(version: newVersion)))
                    .Should().Be(expected);
        }

        [Test]
        public void should_return_true_if_proper()
        {
            var profile = new QualityProfile
            {
                Items = Qualities.QualityFixture.GetDefaultQualities(),
            };

            Subject.IsUpgradable(
                       profile,
                       new QualityModel(Quality.TranslationPatch, new Revision(version: 1)),
                       new QualityModel(Quality.TranslationPatch, new Revision(version: 2)))
                    .Should().Be(UpgradeableRejectReason.None);
        }

        [Test]
        public void should_return_false_if_release_and_existing_file_are_the_same()
        {
            var profile = new QualityProfile
            {
                Items = Qualities.QualityFixture.GetDefaultQualities()
            };

            Subject.IsUpgradable(
                       profile,
                       new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)),
                       new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)))
                   .Should().Be(UpgradeableRejectReason.UpgradesNotAllowed);
        }

        [Test]
        public void should_return_true_if_release_has_higher_quality_and_cutoff_is_not_already_met()
        {
            var profile = new QualityProfile
            {
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true,
                Cutoff = Quality.VerifiedGoodDump.Id
            };

            Subject.IsUpgradable(
                    profile,
                    new QualityModel(Quality.UnverifiedRaw, new Revision(version: 1)),
                    new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)))
                .Should().Be(UpgradeableRejectReason.None);
        }

        [Test]
        public void should_return_false_if_release_has_higher_quality_and_cutoff_is_already_met()
        {
            var profile = new QualityProfile
            {
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = true,
                Cutoff = Quality.UnverifiedRaw.Id
            };

            Subject.IsUpgradable(
                    profile,
                    new QualityModel(Quality.VerifiedGoodDump, new Revision(version: 1)),
                    new QualityModel(Quality.NoIntroVerified, new Revision(version: 1)))
                .Should().Be(UpgradeableRejectReason.QualityCutoff);
        }
    }
}
