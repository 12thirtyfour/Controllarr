using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
{
    public class RenameRomFileServiceFixture : CoreTest<RenameRomFileService>
    {
        private Platform _series;
        private List<RomFile> _episodeFiles;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateNew()
                                     .Build();

            _episodeFiles = Builder<RomFile>.CreateListOfSize(2)
                                                .All()
                                                .With(e => e.PlatformId = _series.Id)
                                                .With(e => e.RegionNumber = 1)
                                                .Build()
                                                .ToList();

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(_series.Id))
                  .Returns(_series);
        }

        private void GivenNoEpisodeFiles()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.Get(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<RomFile>());
        }

        private void GivenEpisodeFiles()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.Get(It.IsAny<IEnumerable<int>>()))
                  .Returns(_episodeFiles);
        }

        private void GivenMovedFiles()
        {
            Mocker.GetMock<IMoveRomFiles>()
                  .Setup(s => s.MoveEpisodeFile(It.IsAny<RomFile>(), _series));
        }

        [Test]
        public void should_not_publish_event_if_no_files_to_rename()
        {
            GivenNoEpisodeFiles();

            Subject.Execute(new RenameFilesCommand(_series.Id, new List<int> { 1 }));

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<PlatformRenamedEvent>()), Times.Never());
        }

        [Test]
        public void should_not_publish_event_if_no_files_are_renamed()
        {
            GivenEpisodeFiles();

            Mocker.GetMock<IMoveRomFiles>()
                  .Setup(s => s.MoveEpisodeFile(It.IsAny<RomFile>(), It.IsAny<Platform>()))
                  .Throws(new SameFilenameException("Same file name", "Filename"));

            Subject.Execute(new RenameFilesCommand(_series.Id, new List<int> { 1 }));

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<PlatformRenamedEvent>()), Times.Never());
        }

        [Test]
        public void should_publish_event_if_files_are_renamed()
        {
            GivenEpisodeFiles();
            GivenMovedFiles();

            Subject.Execute(new RenameFilesCommand(_series.Id, new List<int> { 1 }));

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<PlatformRenamedEvent>()), Times.Once());
        }

        [Test]
        public void should_update_moved_files()
        {
            GivenEpisodeFiles();
            GivenMovedFiles();

            Subject.Execute(new RenameFilesCommand(_series.Id, new List<int> { 1 }));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Update(It.IsAny<RomFile>()), Times.Exactly(2));
        }

        [Test]
        public void should_get_episodefiles_by_ids_only()
        {
            GivenEpisodeFiles();
            GivenMovedFiles();

            var files = new List<int> { 1 };

            Subject.Execute(new RenameFilesCommand(_series.Id, files));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Get(files), Times.Once());
        }

        [Test]
        public void should_clean_up_empty_subfolders_after_publishing_platform_renamed_event()
        {
            GivenEpisodeFiles();
            GivenMovedFiles();

            var callOrder = new List<string>();

            Mocker.GetMock<IEventAggregator>()
                  .Setup(v => v.PublishEvent(It.IsAny<PlatformRenamedEvent>()))
                  .Callback(() => callOrder.Add("event"));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(v => v.RemoveEmptySubfolders(_series.Path))
                  .Callback(() => callOrder.Add("cleanup"));

            Subject.Execute(new RenameFilesCommand(_series.Id, new List<int> { 1 }));

            callOrder.Should().ContainInOrder("event", "cleanup");
        }

        [Test]
        public void should_clean_up_vacated_old_folders_including_os_junk_while_preserving_real_files()
        {
            var seriesDir = Path.Combine(Path.GetTempPath(), "controllarr_rename_cleanup_" + Guid.NewGuid().ToString("N"));
            try
            {
                var oldDir = Path.Combine(seriesDir, "OldRegion", "OldGame");
                var newDir = Path.Combine(seriesDir, "NewRegion");
                var keepDir = Path.Combine(seriesDir, "KeepRegion");
                Directory.CreateDirectory(oldDir);
                Directory.CreateDirectory(keepDir);

                var oldFile = Path.Combine(oldDir, "Game.chd");
                var junkFile = Path.Combine(oldDir, "Thumbs.db");
                var keepFile = Path.Combine(keepDir, "OtherGame.chd");
                File.WriteAllText(oldFile, "rom");
                File.WriteAllText(junkFile, "junk");
                File.WriteAllText(keepFile, "other");

                _series.Path = seriesDir;

                var episodeFile = new RomFile
                {
                    Id = 1,
                    PlatformId = _series.Id,
                    RegionNumber = 1,
                    RelativePath = Path.Combine("OldRegion", "OldGame", "Game.chd")
                };

                Mocker.GetMock<IMediaFileService>()
                      .Setup(s => s.Get(It.IsAny<IEnumerable<int>>()))
                      .Returns(new List<RomFile> { episodeFile });

                Mocker.GetMock<IMoveRomFiles>()
                      .Setup(s => s.MoveEpisodeFile(episodeFile, _series))
                      .Callback(() =>
                      {
                          Directory.CreateDirectory(newDir);
                          File.Move(oldFile, Path.Combine(newDir, "Game.chd"));
                          episodeFile.RelativePath = Path.Combine("NewRegion", "Game.chd");
                      });

                Subject.Execute(new RenameFilesCommand(_series.Id, new List<int> { 1 }));

                Directory.Exists(oldDir).Should().BeFalse();
                Directory.Exists(Path.Combine(seriesDir, "OldRegion")).Should().BeFalse();
                File.Exists(Path.Combine(newDir, "Game.chd")).Should().BeTrue();
                File.Exists(keepFile).Should().BeTrue();
                Directory.Exists(seriesDir).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(seriesDir))
                {
                    Directory.Delete(seriesDir, true);
                }
            }
        }

        [Test]
        public void should_not_propose_colliding_rename_for_already_disambiguated_variants()
        {
            _series.Path = Path.Combine(Path.GetTempPath(), "ControllarrRenameTest");

            var file1 = new RomFile { Id = 1, PlatformId = _series.Id, RegionNumber = 9, RelativePath = Path.Combine("ROM Hacks", "Ultra Pac-Man.zip") };
            var file2 = new RomFile { Id = 2, PlatformId = _series.Id, RegionNumber = 9, RelativePath = Path.Combine("ROM Hacks", "Ultra Pac-Man (Ferrell's Hack).zip") };

            var game1 = new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 9, GameNumber = 1, RomFileId = 1, Title = "Ultra Pac-Man", FinaleType = "Retail (v1.0)" };
            var game2 = new Game { Id = 11, PlatformId = _series.Id, RegionNumber = 9, GameNumber = 2, RomFileId = 2, Title = "Ultra Pac-Man", FinaleType = "Ferrell's Hack" };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(_series.Id))
                  .Returns(new List<Game> { game1, game2 });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(_series.Id))
                  .Returns(new List<RomFile> { file1, file2 });

            var basePath = Path.Combine(_series.Path, "ROM Hacks", "Ultra Pac-Man.zip");
            Mocker.GetMock<IBuildFileNames>()
                  .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), _series, It.IsAny<RomFile>(), ".zip", null))
                  .Returns(basePath);

            var previews = Subject.GetRenamePreviews(_series.Id);

            previews.Should().BeEmpty();
        }

        [Test]
        public void should_propose_disambiguated_rename_when_two_files_would_collide()
        {
            _series.Path = Path.Combine(Path.GetTempPath(), "ControllarrRenameTest");

            var file1 = new RomFile { Id = 1, PlatformId = _series.Id, RegionNumber = 9, RelativePath = Path.Combine("ROM Hacks", "Ultra Pac-Man.zip") };
            var file2 = new RomFile { Id = 2, PlatformId = _series.Id, RegionNumber = 9, RelativePath = Path.Combine("ROM Hacks", "Subfolder", "Ultra Pac-Man.zip") };

            var game1 = new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 9, GameNumber = 1, RomFileId = 1, Title = "Ultra Pac-Man", FinaleType = "Retail (v1.0)" };
            var game2 = new Game { Id = 11, PlatformId = _series.Id, RegionNumber = 9, GameNumber = 2, RomFileId = 2, Title = "Ultra Pac-Man", FinaleType = "Fast Hack" };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(_series.Id))
                  .Returns(new List<Game> { game1, game2 });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(_series.Id))
                  .Returns(new List<RomFile> { file1, file2 });

            var basePath = Path.Combine(_series.Path, "ROM Hacks", "Ultra Pac-Man.zip");
            Mocker.GetMock<IBuildFileNames>()
                  .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), _series, It.IsAny<RomFile>(), ".zip", null))
                  .Returns(basePath);

            var previews = Subject.GetRenamePreviews(_series.Id);

            previews.Should().ContainSingle();
            previews[0].EpisodeFileId.Should().Be(2);
            previews[0].NewPath.Should().Be(Path.Combine("ROM Hacks", "Ultra Pac-Man (Fast Hack).zip"));
        }

        [Test]
        public void should_preserve_compound_xiso_iso_extension_on_rename_and_collision()
        {
            MediaFileExtensions.GetRomExtension("Halo - Combat Evolved.xiso.iso").Should().Be(".xiso.iso");
            MediaFileExtensions.GetRomFileNameWithoutExtension("Halo - Combat Evolved.xiso.iso").Should().Be("Halo - Combat Evolved");

            _series.Path = Path.Combine(Path.GetTempPath(), "Controllarr_XboxTest");

            var game = new Game
            {
                Id = 30,
                PlatformId = _series.Id,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Halo - Combat Evolved",
                FinaleType = "Rev 1",
                RomFileId = 30
            };

            var file = new RomFile
            {
                Id = 30,
                PlatformId = _series.Id,
                RelativePath = Path.Combine("US", "Halo - Combat Evolved", "Halo (USA).xiso.iso")
            };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(_series.Id))
                  .Returns(new List<Game> { game });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(_series.Id))
                  .Returns(new List<RomFile> { file });

            var expectedDest = Path.Combine(_series.Path, "US", "Halo - Combat Evolved", "Halo - Combat Evolved.xiso.iso");
            Mocker.GetMock<IBuildFileNames>()
                  .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), _series, file, ".xiso.iso", null))
                  .Returns(expectedDest);

            var previews = Subject.GetRenamePreviews(_series.Id);

            previews.Should().ContainSingle();
            previews[0].NewPath.Should().Be(Path.Combine("US", "Halo - Combat Evolved", "Halo - Combat Evolved.xiso.iso"));

            var disambiguated = RomFileMovingService.ResolveCollisionFreePath(
                expectedDest,
                Path.Combine(_series.Path, file.RelativePath),
                file,
                new List<Game> { game },
                null,
                _ => false);
            disambiguated.Should().EndWith("Halo - Combat Evolved (Rev 1).xiso.iso");
        }
    }
}
