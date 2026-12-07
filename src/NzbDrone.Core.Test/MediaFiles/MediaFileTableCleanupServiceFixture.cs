using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    public class MediaFileTableCleanupServiceFixture : CoreTest<MediaFileTableCleanupService>
    {
        private const string DELETED_PATH = "ANY FILE WITH THIS PATH IS CONSIDERED DELETED!";
        private List<Game> _episodes;
        private Platform _series;

        [SetUp]
        public void SetUp()
        {
            _episodes = Builder<Game>.CreateListOfSize(10)
                  .Build()
                  .ToList();

            _series = Builder<Platform>.CreateNew()
                                     .With(s => s.Path = @"C:\Test\TV\Series".AsOsAgnostic())
                                     .Build();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(e => e.FileExists(It.Is<string>(c => !c.Contains(DELETED_PATH))))
                  .Returns(true);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns(_episodes);
        }

        private void GivenEpisodeFiles(IEnumerable<RomFile> episodeFiles)
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(c => c.GetFilesBySeries(It.IsAny<int>()))
                  .Returns(episodeFiles.ToList());
        }

        private void GivenFilesAreNotAttachedToEpisode()
        {
            _episodes.ForEach(e => e.EpisodeFileId = 0);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns(_episodes);
        }

        private List<string> FilesOnDisk(IEnumerable<RomFile> episodeFiles)
        {
            return episodeFiles.Select(e => Path.Combine(_series.Path, e.RelativePath)).ToList();
        }

        [Test]
        public void should_skip_files_that_exist_in_disk()
        {
            var episodeFiles = Builder<RomFile>.CreateListOfSize(10)
                .Build();

            GivenEpisodeFiles(episodeFiles);

            Subject.Clean(_series, FilesOnDisk(episodeFiles));

            Mocker.GetMock<IEpisodeService>().Verify(c => c.UpdateEpisode(It.IsAny<Game>()), Times.Never());
        }

        [Test]
        public void should_delete_non_existent_files()
        {
            var episodeFiles = Builder<RomFile>.CreateListOfSize(10)
                .Random(2)
                .With(c => c.RelativePath = DELETED_PATH)
                .Build();

            GivenEpisodeFiles(episodeFiles);

            Subject.Clean(_series, FilesOnDisk(episodeFiles.Where(e => e.RelativePath != DELETED_PATH)));

            Mocker.GetMock<IMediaFileService>().Verify(c => c.Delete(It.Is<RomFile>(e => e.RelativePath == DELETED_PATH), DeleteMediaFileReason.MissingFromDisk), Times.Exactly(2));
        }

        [Test]
        public void should_delete_files_that_dont_belong_to_any_episodes()
        {
            var episodeFiles = Builder<RomFile>.CreateListOfSize(10)
                                .Random(10)
                                .With(c => c.RelativePath = "ExistingPath")
                                .Build();

            GivenEpisodeFiles(episodeFiles);
            GivenFilesAreNotAttachedToEpisode();

            Subject.Clean(_series, FilesOnDisk(episodeFiles));

            Mocker.GetMock<IMediaFileService>().Verify(c => c.Delete(It.IsAny<RomFile>(), DeleteMediaFileReason.NoLinkedEpisodes), Times.Exactly(10));
        }

        [Test]
        public void should_unlink_episode_when_episodeFile_does_not_exist()
        {
            GivenEpisodeFiles(new List<RomFile>());

            Subject.Clean(_series, new List<string>());

            Mocker.GetMock<IEpisodeService>().Verify(c => c.UpdateEpisode(It.Is<Game>(e => e.EpisodeFileId == 0)), Times.Exactly(10));
        }

        [Test]
        public void should_not_update_episode_when_episodeFile_exists()
        {
            var episodeFiles = Builder<RomFile>.CreateListOfSize(10)
                                .Random(10)
                                .With(c => c.RelativePath = "ExistingPath")
                                .Build();

            GivenEpisodeFiles(episodeFiles);

            Subject.Clean(_series, FilesOnDisk(episodeFiles));

            Mocker.GetMock<IEpisodeService>().Verify(c => c.UpdateEpisode(It.IsAny<Game>()), Times.Never());
        }

        [Test]
        public void should_update_relative_path_instead_of_deleting_when_legacy_region_folder_was_migrated()
        {
            var usFile = new RomFile { Id = 1, RelativePath = Path.Combine("USA", "Super Mario World.zip") };
            var eurFile = new RomFile { Id = 2, RelativePath = Path.Combine("Europe", "Sonic.zip") };
            var jpnFile = new RomFile { Id = 3, RelativePath = Path.Combine("Japan", "Mother 2.zip") };
            var episodeFiles = new List<RomFile> { usFile, eurFile, jpnFile };

            _episodes[0].EpisodeFileId = 1;
            _episodes[1].EpisodeFileId = 2;
            _episodes[2].EpisodeFileId = 3;

            GivenEpisodeFiles(episodeFiles);

            var filesOnDisk = new List<string>
            {
                Path.Combine(_series.Path, "US", "Super Mario World.zip"),
                Path.Combine(_series.Path, "EUR", "Sonic.zip"),
                Path.Combine(_series.Path, "JPN", "Mother 2.zip")
            };

            Subject.Clean(_series, filesOnDisk);

            Mocker.GetMock<IMediaFileService>().Verify(c => c.Delete(It.IsAny<RomFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());
            Mocker.GetMock<IMediaFileService>().Verify(c => c.Update(It.Is<RomFile>(f => f.Id == 1 && f.RelativePath == Path.Combine("US", "Super Mario World.zip"))), Times.Once());
            Mocker.GetMock<IMediaFileService>().Verify(c => c.Update(It.Is<RomFile>(f => f.Id == 2 && f.RelativePath == Path.Combine("EUR", "Sonic.zip"))), Times.Once());
            Mocker.GetMock<IMediaFileService>().Verify(c => c.Update(It.Is<RomFile>(f => f.Id == 3 && f.RelativePath == Path.Combine("JPN", "Mother 2.zip"))), Times.Once());
        }
    }
}
