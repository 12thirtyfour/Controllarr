using Controllarr.Core.MediaFiles.GameImport.Specifications;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.EpisodeImport.Specifications
{
    [TestFixture]
    public class FullRegionSpecificationFixture : CoreTest<FullRegionSpecification>
    {
        private LocalGame _localEpisode;

        [SetUp]
        public void Setup()
        {
            _localEpisode = new LocalGame
            {
                Path = @"C:\Test\30 Rock\30.rock.s01e01.avi".AsOsAgnostic(),
                Size = 100,
                Series = Builder<Platform>.CreateNew().Build(),
                FileEpisodeInfo = new ParsedGameInfo
                {
                    FullSeason = false
                }
            };
        }

        [Test]
        public void should_return_true_if_no_fileinfo_available()
        {
            _localEpisode.FileEpisodeInfo = null;
            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_when_file_contains_the_full_season()
        {
            _localEpisode.FileEpisodeInfo.FullSeason = true;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_when_file_does_not_contain_the_full_season()
        {
            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_for_console_rom_file_even_if_full_season_is_true()
        {
            _localEpisode.Path = @"C:\Test\NES\Super Mario Bros (USA).nes".AsOsAgnostic();
            _localEpisode.FileEpisodeInfo.FullSeason = true;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_for_rom_zip_file_even_if_full_season_is_true()
        {
            _localEpisode.Path = @"C:\Test\NES\Super Mario Bros.zip".AsOsAgnostic();
            _localEpisode.FileEpisodeInfo.FullSeason = true;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }
    }
}
