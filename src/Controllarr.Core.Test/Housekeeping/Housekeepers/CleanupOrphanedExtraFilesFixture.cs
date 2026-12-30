using System.Collections.Generic;
using Controllarr.Core.Extras.Others;
using Controllarr.Core.Housekeeping.Housekeepers;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Housekeeping.Housekeepers
{
    [TestFixture]
    public class CleanupOrphanedExtraFilesFixture : DbTest<CleanupOrphanedExtraFiles, OtherExtraFile>
    {
        [Test]
        public void should_delete_extra_files_that_dont_have_a_coresponding_series()
        {
            var episodeFile = Builder<RomFile>.CreateNew()
                .With(h => h.Quality = new QualityModel())
                .With(h => h.Languages = new List<Language> { Language.English })
                .BuildNew();

            Db.Insert(episodeFile);

            var extraFile = Builder<OtherExtraFile>.CreateNew()
                                                    .With(m => m.RomFileId = episodeFile.Id)
                                                    .BuildNew();

            Db.Insert(extraFile);
            Subject.Clean();
            AllStoredModels.Should().BeEmpty();
        }

        [Test]
        public void should_not_delete_extra_files_that_have_a_coresponding_series()
        {
            var series = Builder<Platform>.CreateNew()
                                        .BuildNew();

            var episodeFile = Builder<RomFile>.CreateNew()
                .With(h => h.Quality = new QualityModel())
                .With(h => h.Languages = new List<Language> { Language.English })
                .BuildNew();

            Db.Insert(series);
            Db.Insert(episodeFile);

            var extraFile = Builder<OtherExtraFile>.CreateNew()
                                                    .With(m => m.PlatformId = series.Id)
                                                    .With(m => m.RomFileId = episodeFile.Id)
                                                    .BuildNew();

            Db.Insert(extraFile);
            Subject.Clean();
            AllStoredModels.Should().HaveCount(1);
        }

        [Test]
        public void should_delete_extra_files_that_dont_have_a_coresponding_episode_file()
        {
            var series = Builder<Platform>.CreateNew()
                                        .BuildNew();

            Db.Insert(series);

            var extraFile = Builder<OtherExtraFile>.CreateNew()
                                                    .With(m => m.PlatformId = series.Id)
                                                    .With(m => m.RomFileId = 10)
                                                    .BuildNew();

            Db.Insert(extraFile);
            Subject.Clean();
            AllStoredModels.Should().BeEmpty();
        }

        [Test]
        public void should_not_delete_extra_files_that_have_a_coresponding_episode_file()
        {
            var series = Builder<Platform>.CreateNew()
                                        .BuildNew();

            var episodeFile = Builder<RomFile>.CreateNew()
                .With(h => h.Quality = new QualityModel())
                .With(h => h.Languages = new List<Language> { Language.English })
                .BuildNew();

            Db.Insert(series);
            Db.Insert(episodeFile);

            var extraFile = Builder<OtherExtraFile>.CreateNew()
                                                    .With(m => m.PlatformId = series.Id)
                                                    .With(m => m.RomFileId = episodeFile.Id)
                                                    .BuildNew();

            Db.Insert(extraFile);
            Subject.Clean();
            AllStoredModels.Should().HaveCount(1);
        }

        [Test]
        public void should_delete_extra_files_that_have_episodefileid_of_zero()
        {
            var series = Builder<Platform>.CreateNew()
                                        .BuildNew();

            Db.Insert(series);

            var extraFile = Builder<OtherExtraFile>.CreateNew()
                                                 .With(m => m.PlatformId = series.Id)
                                                 .With(m => m.RomFileId = 0)
                                                 .BuildNew();

            Db.Insert(extraFile);
            Subject.Clean();
            AllStoredModels.Should().HaveCount(0);
        }
    }
}
