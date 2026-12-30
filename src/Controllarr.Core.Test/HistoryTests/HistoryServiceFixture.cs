using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Download;
using Controllarr.Core.History;
using Controllarr.Core.Indexers;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using Controllarr.Core.Test.Qualities;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.HistoryTests
{
    public class HistoryServiceFixture : CoreTest<HistoryService>
    {
        private QualityProfile _profile;
        private QualityProfile _profileCustom;

        [SetUp]
        public void Setup()
        {
            _profile = new QualityProfile
                {
                    Cutoff = Quality.VerifiedGoodDump.Id,
                    Items = QualityFixture.GetDefaultQualities(),
                };

            _profileCustom = new QualityProfile
                {
                    Cutoff = Quality.VerifiedGoodDump.Id,
                    Items = QualityFixture.GetDefaultQualities(Quality.TranslationPatch),
                };
        }

        [Test]
        public void should_use_file_name_for_source_title_if_scene_name_is_null()
        {
            var series = Builder<Platform>.CreateNew().Build();
            var episodes = Builder<Game>.CreateListOfSize(1).Build().ToList();
            var episodeFile = Builder<RomFile>.CreateNew()
                                                  .With(f => f.SceneName = null)
                                                  .Build();

            var localEpisode = new LocalGame
                               {
                                   Series = series,
                                   Episodes = episodes,
                                   Path = @"C:\Test\Unsorted\Series.s01e01.mkv"
                               };

            var downloadClientItem = new DownloadClientItem
                                     {
                                         DownloadClientInfo = new DownloadClientItemClientInfo
                                         {
                                             Protocol = DownloadProtocol.Usenet,
                                             Id = 1,
                                             Name = "sab"
                                         },
                                         DownloadId = "abcd"
                                     };

            Subject.Handle(new GameImportedEvent(localEpisode, episodeFile, new List<DeletedRomFile>(), true, downloadClientItem));

            Mocker.GetMock<IHistoryRepository>()
                .Verify(v => v.Insert(It.Is<GameHistory>(h => h.SourceTitle == Path.GetFileNameWithoutExtension(localEpisode.Path))));
        }

        [Test]
        public void should_fallback_to_imported_file_or_default_quality_when_local_episode_quality_is_null()
        {
            var series = Builder<Platform>.CreateNew().Build();
            var episodes = Builder<Game>.CreateListOfSize(1).Build().ToList();
            var episodeFile = Builder<RomFile>.CreateNew()
                                                  .With(f => f.Quality = new QualityModel(Quality.VerifiedGoodDump))
                                                  .Build();

            var localEpisode = new LocalGame
            {
                Series = series,
                Episodes = episodes,
                Quality = null,
                Path = @"C:\Test\Unsorted\Game.zip"
            };

            var downloadClientItem = new DownloadClientItem
            {
                DownloadClientInfo = new DownloadClientItemClientInfo
                {
                    Protocol = DownloadProtocol.Http,
                    Id = 1,
                    Name = "InternetArchive"
                },
                DownloadId = "dl-quality-fallback"
            };

            Subject.Handle(new GameImportedEvent(localEpisode, episodeFile, new List<DeletedRomFile>(), true, downloadClientItem));

            Mocker.GetMock<IHistoryRepository>()
                .Verify(v => v.Insert(It.Is<GameHistory>(h => h.Quality != null && h.Quality.Quality == Quality.VerifiedGoodDump)), Times.Once());

            episodeFile.Quality = null;
            localEpisode.RomHashVerified = false;

            Subject.Handle(new GameImportedEvent(localEpisode, episodeFile, new List<DeletedRomFile>(), true, downloadClientItem));

            Mocker.GetMock<IHistoryRepository>()
                .Verify(v => v.Insert(It.Is<GameHistory>(h => h.Quality != null && h.Quality.Quality == Quality.Unknown)), Times.Once());
        }
    }
}
