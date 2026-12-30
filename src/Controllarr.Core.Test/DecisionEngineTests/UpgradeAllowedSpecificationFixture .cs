using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class UpgradeAllowedSpecificationFixture : CoreTest<UpgradableSpecification>
    {
        private QualityProfile _qualityProfile;

        [SetUp]
        public void Setup()
        {
            _qualityProfile = new QualityProfile
            {
                Cutoff = Quality.NoIntroVerified.Id,
                Items = Qualities.QualityFixture.GetDefaultQualities(),
                UpgradeAllowed = false
            };
        }

        [Test]
        public void should_return_false_when_quality_is_better_and_upgrading_is_not_allowed()
        {
            _qualityProfile.UpgradeAllowed = false;

            Subject.IsUpgradeAllowed(
                _qualityProfile,
                new QualityModel(Quality.TranslationPatch),
                new QualityModel(Quality.NoIntroVerified))
            .Should().BeFalse();
        }

        [Test]
        public void should_return_true_for_quality_upgrade_when_upgrading_is_allowed()
        {
            _qualityProfile.UpgradeAllowed = true;

            Subject.IsUpgradeAllowed(
                _qualityProfile,
                new QualityModel(Quality.TranslationPatch),
                new QualityModel(Quality.NoIntroVerified))
            .Should().BeTrue();
        }

        [Test]
        public void should_return_true_for_same_quality_when_upgrading_is_allowed()
        {
            _qualityProfile.UpgradeAllowed = true;

            Subject.IsUpgradeAllowed(
                _qualityProfile,
                new QualityModel(Quality.TranslationPatch),
                new QualityModel(Quality.TranslationPatch))
            .Should().BeTrue();
        }

        [Test]
        public void should_return_true_for_same_quality_when_upgrading_is_not_allowed()
        {
            _qualityProfile.UpgradeAllowed = false;

            Subject.IsUpgradeAllowed(
                _qualityProfile,
                new QualityModel(Quality.TranslationPatch),
                new QualityModel(Quality.TranslationPatch))
            .Should().BeTrue();
        }

        [Test]
        public void should_return_true_for_lower_quality_when_upgrading_is_allowed()
        {
            _qualityProfile.UpgradeAllowed = true;

            Subject.IsUpgradeAllowed(
                _qualityProfile,
                new QualityModel(Quality.TranslationPatch),
                new QualityModel(Quality.BetaProto))
            .Should().BeTrue();
        }

        [Test]
        public void should_return_true_for_lower_quality_when_upgrading_is_not_allowed()
        {
            _qualityProfile.UpgradeAllowed = false;

            Subject.IsUpgradeAllowed(
                _qualityProfile,
                new QualityModel(Quality.TranslationPatch),
                new QualityModel(Quality.BetaProto))
            .Should().BeTrue();
        }

        [Test]
        public void should_returntrue_when_quality_is_revision_upgrade_for_same_quality()
        {
            _qualityProfile.UpgradeAllowed = false;

            Subject.IsUpgradeAllowed(
                    _qualityProfile,
                    new QualityModel(Quality.TranslationPatch, new Revision(1)),
                    new QualityModel(Quality.TranslationPatch, new Revision(2)))
                .Should().BeTrue();
        }
    }
}
