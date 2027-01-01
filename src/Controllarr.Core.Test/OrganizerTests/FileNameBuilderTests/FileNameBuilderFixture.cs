using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.OrganizerTests.FileNameBuilderTests
{
    [TestFixture]
    public class FileNameBuilderFixture : CoreTest<FileNameBuilder>
    {
        private Platform _series;
        private Game _episode1;
        private RomFile _romFile;
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>
                    .CreateNew()
                    .With(s => s.Title = "South Park")
                    .Build();

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameEpisodes = true;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);

            _episode1 = Builder<Game>.CreateNew()
                            .With(e => e.Title = "City Sushi")
                            .With(e => e.RegionNumber = 15)
                            .With(e => e.GameNumber = 6)
                            .With(e => e.AbsoluteGameNumber = 100)
                            .Build();

            _romFile = new RomFile { Quality = new QualityModel(Quality.UnverifiedRaw), ReleaseGroup = "ControllarrTest" };

            Mocker.GetMock<IQualityDefinitionService>()
                .Setup(v => v.Get(Moq.It.IsAny<Quality>()))
                .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));
        }

        private void GivenProper()
        {
            _romFile.Quality.Revision.Version = 2;
        }

        private void GivenReal()
        {
            _romFile.Quality.Revision.Real = 1;
        }

        [Test]
        public void should_replace_Series_space_Title()
        {
            _namingConfig.StandardGameFormat = "{Series Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park");
        }

        [Test]
        public void should_replace_Series_underscore_Title()
        {
            _namingConfig.StandardGameFormat = "{Series_Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South_Park");
        }

        [Test]
        public void should_replace_Series_dot_Title()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park");
        }

        [Test]
        public void should_replace_Series_dash_Title()
        {
            _namingConfig.StandardGameFormat = "{Series-Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South-Park");
        }

        [Test]
        public void should_replace_SERIES_TITLE_with_all_caps()
        {
            _namingConfig.StandardGameFormat = "{SERIES TITLE}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("SOUTH PARK");
        }

        [Test]
        public void should_replace_SERIES_TITLE_with_random_casing_should_keep_original_casing()
        {
            _namingConfig.StandardGameFormat = "{sErIES-tItLE}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(_series.Title.Replace(' ', '-'));
        }

        [Test]
        public void should_replace_series_title_with_all_lower_case()
        {
            _namingConfig.StandardGameFormat = "{series title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("south park");
        }

        [Test]
        public void should_cleanup_Series_Title()
        {
            _namingConfig.StandardGameFormat = "{Series.CleanTitle}";
            _series.Title = "South Park (1997)";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.1997");
        }

        [Test]
        public void should_replace_episode_title()
        {
            _namingConfig.StandardGameFormat = "{Episode Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("City Sushi");
        }

        [Test]
        public void should_replace_episode_title_if_pattern_has_random_casing()
        {
            _namingConfig.StandardGameFormat = "{ePisOde-TitLe}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("City-Sushi");
        }

        [Test]
        public void should_replace_season_number_with_single_digit()
        {
            _episode1.RegionNumber = 1;
            _namingConfig.StandardGameFormat = "{season}x{episode}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("1x6");
        }

        [Test]
        public void should_replace_season00_number_with_two_digits()
        {
            _episode1.RegionNumber = 1;
            _namingConfig.StandardGameFormat = "{season:00}x{episode}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("01x6");
        }

        [Test]
        public void should_replace_episode_number_with_single_digit()
        {
            _episode1.RegionNumber = 1;
            _namingConfig.StandardGameFormat = "{season}x{episode}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("1x6");
        }

        [Test]
        public void should_replace_episode00_number_with_two_digits()
        {
            _episode1.RegionNumber = 1;
            _namingConfig.StandardGameFormat = "{season}x{episode:00}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("1x06");
        }

        [Test]
        public void should_replace_quality_title()
        {
            _namingConfig.StandardGameFormat = "{Quality Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("UnverifiedRaw");
        }

        [Test]
        public void should_replace_quality_proper_with_proper()
        {
            _namingConfig.StandardGameFormat = "{Quality Proper}";
            GivenProper();

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("Proper");
        }

        [Test]
        public void should_replace_quality_real_with_real()
        {
            _namingConfig.StandardGameFormat = "{Quality Real}";
            GivenReal();

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("REAL");
        }

        [Test]
        public void should_replace_all_contents_in_pattern()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} - {Episode Title} [{Quality Title}]";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park - S15E06 - City Sushi [UnverifiedRaw]");
        }

        [TestCase("Some Escaped {{ String", "Some Escaped { String")]
        [TestCase("Some Escaped }} String", "Some Escaped } String")]
        [TestCase("Some Escaped {{Series Title}} String", "Some Escaped {Series Title} String")]
        [TestCase("Some Escaped {{{Series Title}}} String", "Some Escaped {South Park} String")]
        public void should_escape_token_in_format(string format, string expected)
        {
            _namingConfig.StandardGameFormat = format;

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(expected);
        }

        [Test]
        public void should_escape_token_in_title()
        {
            _namingConfig.StandardGameFormat = "Some Unescaped {Series Title} String";
            _series.Title = "My {Quality Full} Title";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("Some Unescaped My {Quality Full} Title String");
        }

        [Test]
        public void use_file_name_when_sceneName_is_null()
        {
            _namingConfig.RenameEpisodes = false;
            _romFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(Path.GetFileNameWithoutExtension(_romFile.RelativePath));
        }

        [Test]
        public void use_path_when_sceneName_and_relative_path_are_null()
        {
            _namingConfig.RenameEpisodes = false;
            _romFile.RelativePath = null;
            _romFile.Path = @"C:\Test\Unsorted\Series - S01E01 - Test".AsOsAgnostic();

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(Path.GetFileNameWithoutExtension(_romFile.Path));
        }

        [Test]
        public void use_file_name_when_sceneName_is_not_null()
        {
            _namingConfig.RenameEpisodes = false;
            _romFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _romFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("30.Rock.S01E01.xvid-LOL");
        }

        [Test]
        public void should_replace_illegal_characters_when_renaming_is_disabled()
        {
            _namingConfig.RenameEpisodes = false;
            _namingConfig.ReplaceIllegalCharacters = true;
            _namingConfig.ColonReplacementFormat = ColonReplacementFormat.Smart;

            _romFile.SceneName = "30.Rock.S01E01.xvid:LOL";
            _romFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("30.Rock.S01E01.xvid-LOL");
        }

        [Test]
        public void should_use_release_date_if_series_isDaily_and_not_a_special()
        {
            _namingConfig.DailyGameFormat = "{Series Title} - {release-date} - {Episode Title}";

            _series.Title = "The Daily Show with Jon Stewart";
            _series.SeriesType = SeriesTypes.Daily;

            _episode1.ReleaseDate = "2012-12-13";
            _episode1.Title = "Kristen Stewart";
            _episode1.RegionNumber = 1;
            _episode1.GameNumber = 5;

            _romFile.RegionNumber = 1;

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("The Daily Show with Jon Stewart - 2012-12-13 - Kristen Stewart");
        }

        [Test]
        public void should_use_standard_if_series_isDaily_special()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} - {Episode Title}";

            _series.Title = "The Daily Show with Jon Stewart";
            _series.SeriesType = SeriesTypes.Daily;

            _episode1.ReleaseDate = "2012-12-13";
            _episode1.Title = "Kristen Stewart";
            _episode1.RegionNumber = 0;
            _episode1.GameNumber = 5;

            _romFile.RegionNumber = 0;

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("The Daily Show with Jon Stewart - S00E05 - Kristen Stewart");
        }

        [Test]
        public void should_set_release_date_to_unknown_if_not_available()
        {
            _namingConfig.DailyGameFormat = "{Series Title} - {Release-Date} - {Episode Title}";

            _series.Title = "The Daily Show with Jon Stewart";
            _series.SeriesType = SeriesTypes.Daily;

            _episode1.ReleaseDate = null;
            _episode1.Title = "Kristen Stewart";
            _episode1.RegionNumber = 1;
            _episode1.GameNumber = 5;

            _romFile.RegionNumber = 1;

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("The Daily Show with Jon Stewart - Unknown - Kristen Stewart");
        }

        [Test]
        public void should_not_clean_episode_title_if_there_is_only_one()
        {
            var title = "City Sushi (1)";
            _episode1.Title = title;

            _namingConfig.StandardGameFormat = "{Episode Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(title);
        }

        [Test]
        public void should_should_replace_release_group()
        {
            _namingConfig.StandardGameFormat = "{Release Group}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(_romFile.ReleaseGroup);
        }

        [Test]
        public void should_be_able_to_use_original_title()
        {
            _series.Title = "30 Rock";
            _namingConfig.StandardGameFormat = "{Series Title} - {Original Title}";

            _romFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _romFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("30 Rock - 30.Rock.S01E01.xvid-LOL");
        }

        [Test]
        public void should_trim_periods_from_end_of_episode_title()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} - {Episode Title}";
            _namingConfig.MultiEpisodeStyle = MultiEpisodeStyle.Scene;

            var episode = Builder<Game>.CreateNew()
                            .With(e => e.Title = "Part 1.")
                            .With(e => e.RegionNumber = 6)
                            .With(e => e.GameNumber = 6)
                            .Build();

            Subject.BuildFileName(new List<Game> { episode }, new Platform { Title = "30 Rock" }, _romFile)
                   .Should().Be("30 Rock - S06E06 - Part 1");
        }

        [Test]
        public void should_trim_question_marks_from_end_of_episode_title()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} - {Episode Title}";
            _namingConfig.MultiEpisodeStyle = MultiEpisodeStyle.Scene;

            var episode = Builder<Game>.CreateNew()
                            .With(e => e.Title = "Part 1?")
                            .With(e => e.RegionNumber = 6)
                            .With(e => e.GameNumber = 6)
                            .Build();

            Subject.BuildFileName(new List<Game> { episode }, new Platform { Title = "30 Rock" }, _romFile)
                   .Should().Be("30 Rock - S06E06 - Part 1");
        }

        [Test]
        public void should_replace_double_period_with_single_period()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}.S{season:00}E{episode:00}.{Episode.Title}";

            var episode = Builder<Game>.CreateNew()
                            .With(e => e.Title = "Part 1")
                            .With(e => e.RegionNumber = 6)
                            .With(e => e.GameNumber = 6)
                            .Build();

            Subject.BuildFileName(new List<Game> { episode }, new Platform { Title = "Chicago P.D." }, _romFile)
                   .Should().Be("Chicago.P.D.S06E06.Part.1");
        }

        [Test]
        public void should_replace_triple_period_with_single_period()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}.S{season:00}E{episode:00}.{Episode.Title}";

            var episode = Builder<Game>.CreateNew()
                            .With(e => e.Title = "Part 1")
                            .With(e => e.RegionNumber = 6)
                            .With(e => e.GameNumber = 6)
                            .Build();

            Subject.BuildFileName(new List<Game> { episode }, new Platform { Title = "Chicago P.D.." }, _romFile)
                   .Should().Be("Chicago.P.D.S06E06.Part.1");
        }

        [Test]
        public void should_not_replace_absolute_numbering_when_series_is_not_anime()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}.S{season:00}E{episode:00}.{absolute:00}.{Episode.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.S15E06.City.Sushi");
        }

        [Test]
        public void should_replace_standard_and_absolute_numbering_when_series_is_anime()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _namingConfig.AnimeGameFormat = "{Series.Title}.S{season:00}E{episode:00}.{absolute:00}.{Episode.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.S15E06.100.City.Sushi");
        }

        [Test]
        public void should_replace_standard_numbering_when_series_is_anime()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _namingConfig.AnimeGameFormat = "{Series.Title}.S{season:00}E{episode:00}.{Episode.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.S15E06.City.Sushi");
        }

        [Test]
        public void should_replace_absolute_numbering_when_series_is_anime()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _namingConfig.AnimeGameFormat = "{Series.Title}.{absolute:00}.{Episode.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.100.City.Sushi");
        }

        [Test]
        public void should_replace_duplicate_numbering_individually()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _namingConfig.AnimeGameFormat = "{Series.Title}.{season}x{episode:00}.{absolute:000}\\{Series.Title}.S{season:00}E{episode:00}.{absolute:00}.{Episode.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.15x06.100\\South.Park.S15E06.100.City.Sushi".AsOsAgnostic());
        }

        [Test]
        public void should_replace_individual_season_episode_tokens()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _namingConfig.AnimeGameFormat = "{Series Title} Season {season:0000} Episode {episode:0000}\\{Series.Title}.S{season:00}E{episode:00}.{absolute:00}.{Episode.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park Season 0015 Episode 0006\\South.Park.S15E06.100.City.Sushi".AsOsAgnostic());
        }

        [Test]
        public void should_use_standard_naming_when_anime_episode_has_no_absolute_number()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _episode1.AbsoluteGameNumber = null;

            _namingConfig.StandardGameFormat = "{Series Title} - {season:0}x{episode:00} - {Episode Title}";
            _namingConfig.AnimeGameFormat = "{Series Title} - {absolute:000} - {Episode Title}";

            Subject.BuildFileName(new List<Game> { _episode1, }, _series, _romFile)
                   .Should().Be("South Park - 15x06 - City Sushi");
        }

        [Test]
        public void should_include_affixes_if_value_not_empty()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}.S{season:00}E{episode:00}{_Episode.Title_}{Quality.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.S15E06_City.Sushi_UnverifiedRaw");
        }

        [Test]
        public void should_not_include_affixes_if_value_empty()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}.S{season:00}E{episode:00}{_Episode.Title_}";

            _episode1.Title = "";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.S15E06");
        }

        [Test]
        public void should_use_existing_filename_when_scene_name_is_not_available()
        {
            _namingConfig.RenameEpisodes = true;
            _namingConfig.StandardGameFormat = "{Original Title}";

            _romFile.SceneName = null;
            _romFile.RelativePath = "existing.file.mkv";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(Path.GetFileNameWithoutExtension(_romFile.RelativePath));
        }

        [Test]
        public void should_be_able_to_use_only_original_title()
        {
            _series.Title = "30 Rock";
            _namingConfig.StandardGameFormat = "{Original Title}";

            _romFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _romFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("30.Rock.S01E01.xvid-LOL");
        }

        [Test]
        public void should_allow_period_between_season_and_episode()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}.S{season:00}.E{episode:00}.{Episode.Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South.Park.S15.E06.City.Sushi");
        }

        [Test]
        public void should_allow_space_between_season_and_episode()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00} E{episode:00} - {Episode Title}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park - S15 E06 - City Sushi");
        }

        [Test]
        public void should_replace_quality_proper_with_v2_for_anime_v2()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _namingConfig.AnimeGameFormat = "{Quality Proper}";

            GivenProper();

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("v2");
        }

        [Test]
        public void should_not_include_quality_proper_when_release_is_not_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Quality Title} {Quality Proper}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("UnverifiedRaw");
        }

        [Test]
        public void should_wrap_proper_in_square_brackets()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} [{Quality Title}] {[Quality Proper]}";

            GivenProper();

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park - S15E06 [UnverifiedRaw] [Proper]");
        }

        [Test]
        public void should_not_wrap_proper_in_square_brackets_when_not_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} [{Quality Title}] {[Quality Proper]}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park - S15E06 [UnverifiedRaw]");
        }

        [Test]
        public void should_replace_quality_full_with_quality_title_only_when_not_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} [{Quality Full}]";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park - S15E06 [UnverifiedRaw]");
        }

        [Test]
        public void should_replace_quality_full_with_quality_title_and_proper_only_when_a_proper()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} [{Quality Full}]";

            GivenProper();

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park - S15E06 [UnverifiedRaw Proper]");
        }

        [Test]
        public void should_replace_quality_full_with_quality_title_and_real_when_a_real()
        {
            _namingConfig.StandardGameFormat = "{Series Title} - S{season:00}E{episode:00} [{Quality Full}]";
            GivenReal();

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("South Park - S15E06 [UnverifiedRaw REAL]");
        }

        [TestCase(' ')]
        [TestCase('-')]
        [TestCase('.')]
        [TestCase('_')]
        public void should_trim_extra_separators_from_end_when_quality_proper_is_not_included(char separator)
        {
            _namingConfig.StandardGameFormat = string.Format("{{Quality{0}Title}}{0}{{Quality{0}Proper}}", separator);

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("UnverifiedRaw");
        }

        [TestCase(' ')]
        [TestCase('-')]
        [TestCase('.')]
        [TestCase('_')]
        public void should_trim_extra_separators_from_middle_when_quality_proper_is_not_included(char separator)
        {
            _namingConfig.StandardGameFormat = string.Format("{{Quality{0}Title}}{0}{{Quality{0}Proper}}{0}{{Episode{0}Title}}", separator);

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(string.Format("UnverifiedRaw{0}City{0}Sushi", separator));
        }

        [Test]
        public void should_not_require_a_separator_between_tokens()
        {
            _series.SeriesType = SeriesTypes.Anime;
            _namingConfig.AnimeGameFormat = "[{Release Group}]{Series.CleanTitle}.{absolute:000}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("[ControllarrTest]South.Park.100");
        }

        [Test]
        public void should_be_able_to_use_original_filename_only()
        {
            _series.Title = "30 Rock";
            _namingConfig.StandardGameFormat = "{Original Filename}";

            _romFile.SceneName = "30.Rock.S01E01.xvid-LOL";
            _romFile.RelativePath = "30 Rock - S01E01 - Test";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("30 Rock - S01E01 - Test");
        }

        [Test]
        public void should_use_empty_as_release_group_when_not_available()
        {
            _romFile.ReleaseGroup = null;
            _namingConfig.StandardGameFormat = "{Release Group}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(string.Empty);
        }

        [TestCase("{Episode Title}{-Release Group}", "City Sushi")]
        [TestCase("{Episode Title}{ Release Group}", "City Sushi")]
        [TestCase("{Episode Title}{ [Release Group]}", "City Sushi")]
        public void should_not_use_default_release_group_if_pattern_has_separator(string pattern, string expectedFileName)
        {
            _romFile.ReleaseGroup = null;
            _namingConfig.StandardGameFormat = pattern;

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(expectedFileName);
        }

        [TestCase("0SEC")]
        [TestCase("2HD")]
        [TestCase("IMMERSE")]
        public void should_use_existing_casing_for_release_group(string releaseGroup)
        {
            _romFile.ReleaseGroup = releaseGroup;
            _namingConfig.StandardGameFormat = "{Release Group}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(releaseGroup);
        }

        [Test]
        public void should_replace_release_hash_with_stored_hash()
        {
            _namingConfig.StandardGameFormat = "{Release Hash}";

            _romFile.ReleaseHash = "ABCDEFGH";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be("ABCDEFGH");
        }

        [Test]
        public void should_replace_null_release_hash_with_empty_string()
        {
            _namingConfig.StandardGameFormat = "{Release Hash}";

            _romFile.ReleaseHash = null;

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                   .Should().Be(string.Empty);
        }

        [Test]
        public void should_maintain_ellipsis_in_naming_format()
        {
            _namingConfig.StandardGameFormat = "{Series.Title}.S{season:00}.E{episode:00}...{Episode.CleanTitle}";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("South.Park.S15.E06...City.Sushi");
        }

        [Test]
        public void should_preserve_proto_and_beta_tags_from_finale_type_when_using_game_title_format()
        {
            _namingConfig.StandardGameFormat = "{Game Title}";

            _episode1.Title = "Sonic the Hedgehog (USA)";
            _episode1.FinaleType = "Proto";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Sonic the Hedgehog (USA) (Proto)");

            _episode1.FinaleType = "Beta 1";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Sonic the Hedgehog (USA) (Beta 1)");

            _episode1.FinaleType = "Retail (v1.0)";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Sonic the Hedgehog (USA)");

            _episode1.Title = "Sonic the Hedgehog (USA) (Proto)";
            _episode1.FinaleType = "Proto";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Sonic the Hedgehog (USA) (Proto)");
        }

        [Test]
        public void should_preserve_multi_tag_finale_type_on_filename_but_not_on_disc_folder()
        {
            _namingConfig.DiscGameFormat = "{Game Title}/{Game Title}";
            _episode1.Title = "Road Rash (USA)";
            _episode1.FinaleType = "Disc 1 • Beta";

            var result = Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile, ".chd");
            result.Should().Be(Path.Combine("Road Rash (USA)", "Road Rash (USA) (Disc 1) (Beta).chd"));
        }

        [Test]
        public void should_populate_version_token_from_finale_type_without_duplicating_tag()
        {
            _namingConfig.StandardGameFormat = "{Game Title} ({Version})";
            _episode1.Title = "Road Rash (USA)";
            _episode1.FinaleType = "Proto";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Road Rash (USA) (Proto)");
        }

        [Test]
        public void should_include_non_default_hack_date_and_utility_finale_tags_without_generic_defaults()
        {
            _namingConfig.StandardGameFormat = "{Game Title}";

            _episode1.Title = "Ultra Pac-Man";
            _episode1.FinaleType = "Ferrell's Hack";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Ultra Pac-Man (Ferrell's Hack)");

            _episode1.Title = "Xari Arena";
            _episode1.FinaleType = "Proto • 1983-08-30";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Xari Arena (Proto) (1983-08-30)");

            _episode1.Title = "Sprite Test";
            _episode1.FinaleType = "Utility • 320A Mode";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Sprite Test (320A Mode)");

            _episode1.Title = "Super Mario World";
            _episode1.FinaleType = "Retail (v1.0) • Unknown";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile)
                .Should().Be("Super Mario World");
        }

        [Test]
        public void should_preserve_actual_rom_revision_instead_of_stamping_catalog_rev_2()
        {
            _namingConfig.StandardGameFormat = "{Game Title}";
            _episode1.Title = "Castlevania";
            _episode1.FinaleType = "Rev 2";

            _romFile.SceneName = null;
            _romFile.OriginalFilePath = null;
            _romFile.RelativePath = "US/Castlevania (Rev 1).zip";

            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile, ".zip")
                .Should().Be("Castlevania (Rev 1).zip");

            _romFile.RelativePath = "US/Castlevania.zip";
            Subject.BuildFileName(new List<Game> { _episode1 }, _series, _romFile, ".zip")
                .Should().Be("Castlevania.zip");
        }
    }
}
