using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.History;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.EpisodeImport
{
    [TestFixture]
    public class ImportApprovedGamesFixture : CoreTest<ImportApprovedGames>
    {
        private List<ImportDecision> _rejectedDecisions;
        private List<ImportDecision> _approvedDecisions;

        private DownloadClientItem _downloadClientItem;

        [SetUp]
        public void Setup()
        {
            _rejectedDecisions = new List<ImportDecision>();
            _approvedDecisions = new List<ImportDecision>();

            var outputPath = @"C:\Test\Unsorted\TV\30.Rock.S01E01".AsOsAgnostic();

            var series = Builder<Platform>.CreateNew()
                                        .With(e => e.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() })
                                        .With(s => s.Path = @"C:\Test\TV\30 Rock".AsOsAgnostic())
                                        .Build();

            var episodes = Builder<Game>.CreateListOfSize(5)
                                           .Build();

            _rejectedDecisions.Add(new ImportDecision(new LocalGame(), new ImportRejection(ImportRejectionReason.Unknown, "Rejected!")));
            _rejectedDecisions.Add(new ImportDecision(new LocalGame(), new ImportRejection(ImportRejectionReason.Unknown, "Rejected!")));
            _rejectedDecisions.Add(new ImportDecision(new LocalGame(), new ImportRejection(ImportRejectionReason.Unknown, "Rejected!")));
            _rejectedDecisions.ForEach(r => r.LocalEpisode.FileEpisodeInfo = new ParsedGameInfo());

            foreach (var episode in episodes)
            {
                _approvedDecisions.Add(new ImportDecision(
                                           new LocalGame
                                               {
                                                   Series = series,
                                                   Episodes = new List<Game> { episode },
                                                   Path = Path.Combine(series.Path, "30 Rock - S01E01 - Pilot.avi"),
                                                   Quality = new QualityModel(Quality.NoIntroVerified),
                                                   ReleaseGroup = "DRONE",
                                                   FileEpisodeInfo = new ParsedGameInfo()
                                               }));
            }

            Mocker.GetMock<IUpgradeMediaFiles>()
                  .Setup(s => s.UpgradeEpisodeFile(It.IsAny<RomFile>(), It.IsAny<LocalGame>(), It.IsAny<bool>()))
                  .Returns(new RomFileMoveResult());

            Mocker.GetMock<IHistoryService>()
                .Setup(x => x.FindByDownloadId(It.IsAny<string>()))
                .Returns(new List<GameHistory>());

            _downloadClientItem = Builder<DownloadClientItem>.CreateNew()
                .With(d => d.OutputPath = new OsPath(outputPath))
                .Build();
        }

        private void GivenNewDownload()
        {
            _approvedDecisions.ForEach(a => a.LocalEpisode.Path = Path.Combine(_downloadClientItem.OutputPath.ToString(), Path.GetFileName(a.LocalEpisode.Path)));
        }

        private void GivenExistingFileOnDisk()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesWithRelativePath(It.IsAny<int>(), It.IsAny<string>()))
                  .Returns(new List<RomFile>());
        }

        [Test]
        public void should_not_import_any_if_there_are_no_approved_decisions()
        {
            Subject.Import(_rejectedDecisions, false).Where(i => i.Result == ImportResultType.Imported).Should().BeEmpty();

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.IsAny<RomFile>()), Times.Never());
        }

        [Test]
        public void should_import_each_approved()
        {
            GivenExistingFileOnDisk();

            Subject.Import(_approvedDecisions, false).Should().HaveCount(5);
        }

        [Test]
        public void should_only_import_approved()
        {
            GivenExistingFileOnDisk();

            var all = new List<ImportDecision>();
            all.AddRange(_rejectedDecisions);
            all.AddRange(_approvedDecisions);

            var result = Subject.Import(all, false);

            result.Should().HaveCount(all.Count);
            result.Where(i => i.Result == ImportResultType.Imported).Should().HaveCount(_approvedDecisions.Count);
        }

        [Test]
        public void should_only_import_each_episode_once()
        {
            GivenExistingFileOnDisk();

            var all = new List<ImportDecision>();
            all.AddRange(_approvedDecisions);
            all.Add(new ImportDecision(_approvedDecisions.First().LocalEpisode));

            var result = Subject.Import(all, false);

            result.Where(i => i.Result == ImportResultType.Imported).Should().HaveCount(_approvedDecisions.Count);
        }

        [Test]
        public void should_move_new_downloads()
        {
            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true);

            Mocker.GetMock<IUpgradeMediaFiles>()
                  .Verify(v => v.UpgradeEpisodeFile(It.IsAny<RomFile>(), _approvedDecisions.First().LocalEpisode, false),
                          Times.Once());
        }

        [Test]
        public void should_publish_GameImportedEvent_for_new_downloads()
        {
            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true);

            Mocker.GetMock<IEventAggregator>()
                .Verify(v => v.PublishEvent(It.IsAny<GameImportedEvent>()), Times.Once());
        }

        [Test]
        public void should_not_move_existing_files()
        {
            GivenExistingFileOnDisk();

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, false);

            Mocker.GetMock<IUpgradeMediaFiles>()
                  .Verify(v => v.UpgradeEpisodeFile(It.IsAny<RomFile>(), _approvedDecisions.First().LocalEpisode, false),
                          Times.Never());
        }

        [Test]
        public void should_import_larger_files_first()
        {
            GivenExistingFileOnDisk();

            var fileDecision = _approvedDecisions.First();
            fileDecision.LocalEpisode.Size = 1.Gigabytes();

            var sampleDecision = new ImportDecision(
                new LocalGame
                 {
                     Series = fileDecision.LocalEpisode.Series,
                     Episodes = new List<Game> { fileDecision.LocalEpisode.Episodes.First() },
                     Path = @"C:\Test\TV\30 Rock\30 Rock - S01E01 - Pilot.avi".AsOsAgnostic(),
                     Quality = new QualityModel(Quality.NoIntroVerified),
                     Size = 80.Megabytes()
                 });

            var all = new List<ImportDecision>();
            all.Add(fileDecision);
            all.Add(sampleDecision);

            var results = Subject.Import(all, false);

            results.Should().HaveCount(all.Count);
            results.Should().ContainSingle(d => d.Result == ImportResultType.Imported);
            results.Should().ContainSingle(d => d.Result == ImportResultType.Imported && d.ImportDecision.LocalEpisode.Size == fileDecision.LocalEpisode.Size);
        }

        [Test]
        public void should_copy_when_cannot_move_files_downloads()
        {
            GivenNewDownload();
            _downloadClientItem.Title = "30.Rock.S01E01";
            _downloadClientItem.CanMoveFiles = false;

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, _downloadClientItem);

            Mocker.GetMock<IUpgradeMediaFiles>()
                  .Verify(v => v.UpgradeEpisodeFile(It.IsAny<RomFile>(), _approvedDecisions.First().LocalEpisode, true), Times.Once());
        }

        [Test]
        public void should_use_override_importmode()
        {
            GivenNewDownload();
            _downloadClientItem.Title = "30.Rock.S01E01";
            _downloadClientItem.CanMoveFiles = false;

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, _downloadClientItem, ImportMode.Move);

            Mocker.GetMock<IUpgradeMediaFiles>()
                  .Verify(v => v.UpgradeEpisodeFile(It.IsAny<RomFile>(), _approvedDecisions.First().LocalEpisode, false), Times.Once());
        }

        [Test]
        public void should_use_file_name_only_for_download_client_item_without_a_job_folder()
        {
            var fileName = "Series.Title.S01E01.720p.HDTV.x264-Controllarr.mkv";
            var path = Path.Combine(@"C:\Test\Unsorted\TV\".AsOsAgnostic(), fileName);

            _downloadClientItem.OutputPath = new OsPath(path);
            _approvedDecisions.First().LocalEpisode.Path = path;

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, _downloadClientItem);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == fileName)));
        }

        [Test]
        public void should_use_folder_and_file_name_only_for_download_client_item_with_a_job_folder()
        {
            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = Path.Combine(@"C:\Test\Unsorted\TV\".AsOsAgnostic(), name);

            _downloadClientItem.OutputPath = new OsPath(outputPath);
            _approvedDecisions.First().LocalEpisode.Path = Path.Combine(outputPath, name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, _downloadClientItem);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}\\{name}.mkv".AsOsAgnostic())));
        }

        [Test]
        public void should_include_intermediate_folders_for_download_client_item_with_a_job_folder()
        {
            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = Path.Combine(@"C:\Test\Unsorted\TV\".AsOsAgnostic(), name);

            _downloadClientItem.OutputPath = new OsPath(outputPath);
            _approvedDecisions.First().LocalEpisode.Path = Path.Combine(outputPath, "subfolder", name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, _downloadClientItem);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}\\subfolder\\{name}.mkv".AsOsAgnostic())));
        }

        [Test]
        public void should_use_folder_info_release_title_to_find_relative_path()
        {
            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = Path.Combine(@"C:\Test\Unsorted\TV\".AsOsAgnostic(), name);
            var localEpisode = _approvedDecisions.First().LocalEpisode;

            localEpisode.FolderEpisodeInfo = new ParsedGameInfo { ReleaseTitle = name };
            localEpisode.Path = Path.Combine(outputPath, "subfolder", name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, null);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}\\subfolder\\{name}.mkv".AsOsAgnostic())));
        }

        [Test]
        public void should_get_relative_path_when_there_is_no_grandparent_windows()
        {
            WindowsOnly();

            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = @"C:\";
            var localEpisode = _approvedDecisions.First().LocalEpisode;

            localEpisode.FolderEpisodeInfo = new ParsedGameInfo { ReleaseTitle = name };
            localEpisode.Path = Path.Combine(outputPath, name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, null);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}.mkv".AsOsAgnostic())));
        }

        [Test]
        public void should_get_relative_path_when_there_is_no_grandparent_mono()
        {
            PosixOnly();

            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = "/";
            var localEpisode = _approvedDecisions.First().LocalEpisode;

            localEpisode.FolderEpisodeInfo = new ParsedGameInfo { ReleaseTitle = name };
            localEpisode.Path = Path.Combine(outputPath, name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, null);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}.mkv".AsOsAgnostic())));
        }

        [Test]
        public void should_get_relative_path_when_there_is_no_grandparent_for_UNC_path()
        {
            WindowsOnly();

            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = @"\\server\share";
            var localEpisode = _approvedDecisions.First().LocalEpisode;

            localEpisode.FolderEpisodeInfo = new ParsedGameInfo { ReleaseTitle = name };
            localEpisode.Path = Path.Combine(outputPath, name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, null);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}.mkv")));
        }

        [Test]
        public void should_use_folder_info_release_title_to_find_relative_path_when_file_is_not_in_download_client_item_output_directory()
        {
            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = Path.Combine(@"C:\Test\Unsorted\TV\".AsOsAgnostic(), name);
            var localEpisode = _approvedDecisions.First().LocalEpisode;

            _downloadClientItem.OutputPath = new OsPath(Path.Combine(@"C:\Test\Unsorted\TV-Other\".AsOsAgnostic(), name));
            localEpisode.FolderEpisodeInfo = new ParsedGameInfo { ReleaseTitle = name };
            localEpisode.Path = Path.Combine(outputPath, "subfolder", name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, _downloadClientItem);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}\\subfolder\\{name}.mkv".AsOsAgnostic())));
        }

        [Test]
        public void should_delete_existing_metadata_files_with_the_same_path()
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesWithRelativePath(It.IsAny<int>(), It.IsAny<string>()))
                  .Returns(Builder<RomFile>.CreateListOfSize(1).BuildList());

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, false);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<RomFile>(), DeleteMediaFileReason.ManualOverride), Times.Once());
        }

        [Test]
        public void should_use_folder_info_release_title_to_find_relative_path_when_download_client_item_has_an_empty_output_path()
        {
            var name = "Series.Title.S01E01.720p.HDTV.x264-Controllarr";
            var outputPath = Path.Combine(@"C:\Test\Unsorted\TV\".AsOsAgnostic(), name);
            var localEpisode = _approvedDecisions.First().LocalEpisode;

            _downloadClientItem.OutputPath = default(OsPath);
            localEpisode.FolderEpisodeInfo = new ParsedGameInfo { ReleaseTitle = name };
            localEpisode.Path = Path.Combine(outputPath, "subfolder", name + ".mkv");

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true, _downloadClientItem);

            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.Is<RomFile>(c => c.OriginalFilePath == $"{name}\\subfolder\\{name}.mkv".AsOsAgnostic())));
        }

        [Test]
        public void should_include_scene_name_with_new_downloads()
        {
            var firstDecision = _approvedDecisions.First();
            firstDecision.LocalEpisode.SceneName = "Series.Title.S01E01.dvdrip-DRONE";

            Subject.Import(new List<ImportDecision> { _approvedDecisions.First() }, true);

            Mocker.GetMock<IUpgradeMediaFiles>()
                  .Verify(v => v.UpgradeEpisodeFile(It.Is<RomFile>(e => e.SceneName == firstDecision.LocalEpisode.SceneName), _approvedDecisions.First().LocalEpisode, false),
                      Times.Once());
        }

        [TestCase(true, nameof(Quality.VerifiedGoodDump))]
        [TestCase(false, nameof(Quality.Unknown))]
        public void should_default_null_quality_before_adding_rom_file(bool romHashVerified, string expectedQualityName)
        {
            var decision = _approvedDecisions.First();
            decision.LocalEpisode.Quality = null;
            decision.LocalEpisode.RomHashVerified = romHashVerified;

            var expectedQuality = romHashVerified ? Quality.VerifiedGoodDump : Quality.Unknown;

            Subject.Import(new List<ImportDecision> { decision }, true);

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Add(It.Is<RomFile>(e => e.Quality != null && e.Quality.Quality == expectedQuality)),
                      Times.Once());
        }

        [Test]
        public void should_skip_duplicate_rom_hash_within_same_import_batch()
        {
            GivenExistingFileOnDisk();

            var first = _approvedDecisions[0];
            var second = _approvedDecisions[1];
            first.LocalEpisode.Path = Path.Combine(first.LocalEpisode.Series.Path, "Game1.nes");
            first.LocalEpisode.ReleaseHash = "deadbeef";
            second.LocalEpisode.Path = Path.Combine(second.LocalEpisode.Series.Path, "Game2.nes");
            second.LocalEpisode.ReleaseHash = "deadbeef";

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(first.LocalEpisode.Series.Id))
                .Returns(new List<RomFile>());

            var results = Subject.Import(new List<ImportDecision> { first, second }, false);

            results.Count(r => r.Result == ImportResultType.Imported).Should().Be(1);
            results.Count(r => r.Result == ImportResultType.Skipped).Should().Be(1);
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.IsAny<RomFile>()), Times.Once());
        }

        [Test]
        public void should_skip_rom_file_with_no_hash()
        {
            GivenExistingFileOnDisk();

            var decision = _approvedDecisions[0];
            decision.LocalEpisode.Path = Path.Combine(decision.LocalEpisode.Series.Path, "Unhashed.nes");
            decision.LocalEpisode.ReleaseHash = null;
            decision.LocalEpisode.ChdHash = null;
            decision.LocalEpisode.RomHashes = new Dictionary<string, string>();
            decision.LocalEpisode.RomHashVerified = false;

            var results = Subject.Import(new List<ImportDecision> { decision }, false);

            results.Should().ContainSingle(r => r.Result == ImportResultType.Skipped);
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.IsAny<RomFile>()), Times.Never());
        }

        [Test]
        public void should_not_throw_when_excluding_relative_path_on_existing_platform_files()
        {
            GivenExistingFileOnDisk();

            var series = _approvedDecisions[0].LocalEpisode.Series;
            var existingFiles = new List<RomFile>
            {
                new RomFile
                {
                    PlatformId = series.Id,
                    RelativePath = "US/101-in-1 Explosive Megamix.wad",
                    ReleaseHash = "deadbeef"
                },
                new RomFile
                {
                    PlatformId = series.Id,
                    RelativePath = "EUR/Pokemon Rumble.wad",
                    ReleaseHash = "cafebabe"
                }
            };

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(series.Id))
                .Returns(existingFiles);

            var selfFileDecision = _approvedDecisions[0];
            selfFileDecision.LocalEpisode.Path = Path.Combine(series.Path, "US", "101-in-1 Explosive Megamix.wad");
            selfFileDecision.LocalEpisode.ReleaseHash = "deadbeef";

            var duplicateDecision = _approvedDecisions[1];
            duplicateDecision.LocalEpisode.Path = Path.Combine(series.Path, "US", "Another Copy.wad");
            duplicateDecision.LocalEpisode.ReleaseHash = "cafebabe";

            var results = Subject.Import(new List<ImportDecision> { selfFileDecision, duplicateDecision }, false);

            results.Should().HaveCount(2);
            results[0].Result.Should().Be(ImportResultType.Imported);
            results[1].Result.Should().Be(ImportResultType.Skipped);
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.IsAny<RomFile>()), Times.Once());
        }

        [Test]
        public void should_import_when_platform_quality_profile_lazy_loaded_is_null()
        {
            GivenExistingFileOnDisk();

            var decision = _approvedDecisions[0];
            decision.LocalEpisode.Series.QualityProfile = null;
            decision.LocalEpisode.Path = Path.Combine(decision.LocalEpisode.Series.Path, "EUR", "Harvest Moon GB.zip");
            decision.LocalEpisode.ReleaseHash = "deadbeef";
            decision.LocalEpisode.RomHashVerified = true;

            var results = Subject.Import(new List<ImportDecision> { decision }, true);

            results.Should().ContainSingle(r => r.Result == ImportResultType.Imported);
            Mocker.GetMock<IMediaFileService>().Verify(v => v.Add(It.IsAny<RomFile>()), Times.Once());
        }

        [Test]
        public void should_adopt_in_place_when_upgrade_throws_same_filename_exception()
        {
            GivenExistingFileOnDisk();

            var decision = _approvedDecisions[0];
            var targetPath = Path.Combine(decision.LocalEpisode.Series.Path, "US", "Super Mario Bros.zip");
            decision.LocalEpisode.Path = targetPath;
            decision.LocalEpisode.ReleaseHash = "deadbeef";
            decision.LocalEpisode.RomHashVerified = true;

            Mocker.GetMock<IUpgradeMediaFiles>()
                .Setup(s => s.UpgradeEpisodeFile(It.IsAny<RomFile>(), It.IsAny<LocalGame>(), It.IsAny<bool>()))
                .Throws(new SameFilenameException("File not moved, source and destination are the same", targetPath));

            var results = Subject.Import(new List<ImportDecision> { decision }, true);

            results.Should().ContainSingle(r => r.Result == ImportResultType.Imported);
            Mocker.GetMock<IMediaFileService>().Verify(
                v => v.Add(It.Is<RomFile>(f => f.RelativePath == Path.Combine("US", "Super Mario Bros.zip"))),
                Times.Once());
            Mocker.GetMock<Controllarr.Core.Extras.IExtraService>().Verify(
                v => v.ImportEpisode(It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<bool>()),
                Times.Never());
        }

        [Test]
        public void should_not_trigger_rename_when_expected_path_in_same_folder_already_exists()
        {
            GivenExistingFileOnDisk();

            var decision = _approvedDecisions[0];
            var existingPath = Path.Combine(decision.LocalEpisode.Series.Path, "US", "Castlevania (Rev 1).zip");
            var expectedPath = Path.Combine(decision.LocalEpisode.Series.Path, "US", "Castlevania (Rev 2).zip");
            decision.LocalEpisode.Path = existingPath;
            decision.LocalEpisode.ReleaseHash = "deadbeef";
            decision.LocalEpisode.RomHashVerified = true;

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(existingPath))
                .Returns(true);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(expectedPath))
                .Returns(true);
            Mocker.GetMock<Controllarr.Core.Organizer.IBuildFileNames>()
                .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), decision.LocalEpisode.Series, It.IsAny<RomFile>(), ".zip", null))
                .Returns(expectedPath);

            var results = Subject.Import(new List<ImportDecision> { decision }, false);

            results.Should().ContainSingle(r => r.Result == ImportResultType.Imported);
            Mocker.GetMock<IUpgradeMediaFiles>()
                .Verify(v => v.UpgradeEpisodeFile(It.IsAny<RomFile>(), It.IsAny<LocalGame>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<IMediaFileService>()
                .Verify(v => v.Add(It.Is<RomFile>(f => f.RelativePath == Path.Combine("US", "Castlevania (Rev 1).zip"))), Times.Once());
        }
    }
}
