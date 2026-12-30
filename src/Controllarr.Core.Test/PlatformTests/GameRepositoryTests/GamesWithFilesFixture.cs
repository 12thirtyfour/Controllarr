using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests.GameRepositoryTests
{
    [TestFixture]
    public class GamesWithFilesFixture : DbTest<EpisodeRepository, Game>
    {
        private const int SERIES_ID = 1;
        private List<Game> _episodes;
        private List<RomFile> _episodeFiles;

        [SetUp]
        public void Setup()
        {
            _episodeFiles = Builder<RomFile>.CreateListOfSize(5)
                                                .All()
                                                .With(c => c.Quality = new QualityModel())
                                                .With(c => c.Languages = new List<Language> { Language.English })
                                                .BuildListOfNew();

            Db.InsertMany(_episodeFiles);

            _episodes = Builder<Game>.CreateListOfSize(10)
                                        .All()
                                        .With(e => e.RomFileId = 0)
                                        .With(e => e.PlatformId = SERIES_ID)
                                        .BuildListOfNew()
                                        .ToList();

            for (var i = 0; i < _episodeFiles.Count; i++)
            {
                _episodes[i].RomFileId = _episodeFiles[i].Id;
            }

            Db.InsertMany(_episodes);
        }

        [Test]
        public void should_only_get_files_that_have_episode_files()
        {
            var result = Subject.EpisodesWithFiles(SERIES_ID);

            result.Should().OnlyContain(e => e.RomFileId > 0);
            result.Should().HaveCount(_episodeFiles.Count);
        }

        [Test]
        public void should_only_contain_episodes_for_the_given_series()
        {
            var episodeFile = Builder<RomFile>.CreateNew()
                                                  .With(f => f.RelativePath = "another path")
                                                  .With(c => c.Quality = new QualityModel())
                                                  .With(c => c.Languages = new List<Language> { Language.English })
                                                  .BuildNew();

            Db.Insert(episodeFile);

            var episode = Builder<Game>.CreateNew()
                                          .With(e => e.PlatformId = SERIES_ID + 10)
                                          .With(e => e.RomFileId = episodeFile.Id)
                                          .BuildNew();

            Db.Insert(episode);

            Subject.EpisodesWithFiles(episode.PlatformId).Should().OnlyContain(e => e.PlatformId == episode.PlatformId);
        }

        [Test]
        public void should_have_episode_file_loaded()
        {
            Subject.EpisodesWithFiles(SERIES_ID).Should().OnlyContain(e => e.RomFile.IsLoaded);
        }
    }
}
