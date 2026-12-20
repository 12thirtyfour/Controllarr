using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using FizzWare.NBuilder;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles.Intake;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Platforms.Commands;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.PlatformTests
{
    [TestFixture]
    public class AddPlatformFixture : CoreTest<AddPlatformService>
    {
        private Platform _fakeSeries;

        [SetUp]
        public void Setup()
        {
            _fakeSeries = Builder<Platform>
                .CreateNew()
                .With(s => s.Path = null)
                .Build();
            Mocker.SetConstant<IRomIntakePipeline>(Mocker.Resolve<RomIntakePipeline>());
        }

        private void GivenValidSeries(int tvdbId)
        {
            Mocker.GetMock<IProvidePlatformInfo>()
                  .Setup(s => s.GetSeriesInfo(tvdbId, Language.English, It.IsAny<string>()))
                  .Returns(new Tuple<Platform, List<Game>>(_fakeSeries, new List<Game>()));
        }

        private void GivenValidPath()
        {
            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetSeriesFolder(It.IsAny<Platform>(), null))
                  .Returns<Platform, NamingConfig>((c, n) => c.Title);

            Mocker.GetMock<IAddPlatformValidator>()
                  .Setup(s => s.Validate(It.IsAny<Platform>()))
                  .Returns(new ValidationResult());
        }

        [Test]
        public void should_be_able_to_add_a_series_without_passing_in_title()
        {
            var newSeries = new Platform
            {
                CatalogId = 1,
                RootFolderPath = @"C:\Test\TV",
                Language = Language.English
            };

            GivenValidSeries(newSeries.CatalogId);
            GivenValidPath();

            var series = Subject.AddSeries(newSeries);

            series.Title.Should().Be(_fakeSeries.Title);
        }

        [Test]
        public void should_have_proper_path()
        {
            var newSeries = new Platform
                            {
                                CatalogId = 1,
                                RootFolderPath = @"C:\Test\TV",
                                Language = Language.English
                            };

            GivenValidSeries(newSeries.CatalogId);
            GivenValidPath();

            var series = Subject.AddSeries(newSeries);

            series.Path.Should().Be(Path.Combine(newSeries.RootFolderPath, _fakeSeries.Title));
        }

        [Test]
        public void should_throw_if_series_validation_fails()
        {
            var newSeries = new Platform
            {
                CatalogId = 1,
                Path = @"C:\Test\TV\Title1",
                Language = Language.English
            };

            GivenValidSeries(newSeries.CatalogId);

            Mocker.GetMock<IAddPlatformValidator>()
                  .Setup(s => s.Validate(It.IsAny<Platform>()))
                  .Returns(new ValidationResult(new List<ValidationFailure>
                                                {
                                                    new ValidationFailure("Path", "Test validation failure")
                                                }));

            Assert.Throws<ValidationException>(() => Subject.AddSeries(newSeries));
        }

        [Test]
        public void should_throw_if_series_cannot_be_found()
        {
            var newSeries = new Platform
            {
                CatalogId = 1,
                Path = @"C:\Test\TV\Title1",
                Language = Language.English
            };

            Mocker.GetMock<IProvidePlatformInfo>()
                  .Setup(s => s.GetSeriesInfo(newSeries.CatalogId, Language.English, It.IsAny<string>()))
                  .Throws(new SeriesNotFoundException(newSeries.CatalogId));

            Mocker.GetMock<IAddPlatformValidator>()
                  .Setup(s => s.Validate(It.IsAny<Platform>()))
                  .Returns(new ValidationResult(new List<ValidationFailure>
                                                {
                                                    new ValidationFailure("Path", "Test validation failure")
                                                }));

            Assert.Throws<ValidationException>(() => Subject.AddSeries(newSeries));

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_fetch_series_info_using_the_language_on_the_series()
        {
            var newSeries = new Platform
            {
                CatalogId = 1,
                RootFolderPath = @"C:\Test\TV",
                Language = Language.Spanish
            };

            Mocker.GetMock<IProvidePlatformInfo>()
                  .Setup(s => s.GetSeriesInfo(newSeries.CatalogId, Language.Spanish, It.IsAny<string>()))
                  .Returns(new Tuple<Platform, List<Game>>(_fakeSeries, new List<Game>()));

            GivenValidPath();

            var series = Subject.AddSeries(newSeries);

            series.Language.Should().Be(Language.Spanish);

            Mocker.GetMock<IProvidePlatformInfo>()
                  .Verify(s => s.GetSeriesInfo(newSeries.CatalogId, Language.Spanish, It.IsAny<string>()), Times.Once());
        }

        [Test]
        public void should_return_existing_platform_if_already_added_by_tvdbid()
        {
            var existing = new Platform { Id = 42, Title = "Nintendo 3DS", CatalogId = 1045, TitleSlug = "3ds" };
            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByTvdbId(1045))
                  .Returns(existing);

            var newSeries = new Platform
            {
                CatalogId = 1045,
                Title = "Nintendo 3DS",
                TitleSlug = "3ds"
            };

            var result = Subject.AddSeries(newSeries);

            result.Should().BeSameAs(existing);
            Mocker.GetMock<IPlatformService>()
                  .Verify(s => s.AddSeries(It.IsAny<Platform>()), Times.Never());
        }

        [Test]
        public void should_refresh_existing_platform_and_queue_command_when_importing_list_containing_existing_platform()
        {
            var existing = new Platform { Id = 42, Title = "Nintendo Game Boy", CatalogId = 1007, TitleSlug = "gb", Path = @"C:\Games\Game Boy" };
            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AllSeriesTvdbIds())
                  .Returns(new Dictionary<int, int> { { 42, 1007 } });

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByTvdbId(1007))
                  .Returns(existing);

            var incoming = new Platform
            {
                CatalogId = 1007,
                Title = "Nintendo Game Boy",
                TitleSlug = "gb",
                Path = @"C:\Games\Game Boy.zip"
            };

            var results = Subject.AddSeries(new List<Platform> { incoming });

            results.Should().ContainSingle();
            results[0].Should().BeSameAs(existing);

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(q => q.Push(It.Is<ImportPlatformFilesCommand>(c => c.SeriesId == 42 && c.IncomingPaths.Contains(@"C:\Games\Game Boy.zip"))), Times.Once());
        }

        [Test]
        public void should_execute_import_platform_files_command_and_queue_refresh()
        {
            var platform = new Platform
            {
                Id = 42,
                Title = "Nintendo Game Boy",
                CatalogId = 1007,
                TitleSlug = "gb",
                Path = @"C:\Games\Game Boy"
            };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(42))
                  .Returns(platform);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(It.IsAny<string>()))
                  .Returns(true);

            Subject.Execute(new ImportPlatformFilesCommand(42, new List<string> { @"C:\Downloads\GB" }, populateLibraryInfo: false));

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(q => q.Push(It.Is<RefreshPlatformCommand>(c => c.SeriesIds.Contains(42))), Times.Once());
        }

        [Test]
        public void should_return_existing_platform_if_already_added_by_title()
        {
            var existing = new Platform { Id = 99, Title = "Nintendo Entertainment System", CatalogId = 1001, TitleSlug = "nes" };
            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByTitle("Nintendo Entertainment System"))
                  .Returns(existing);

            var newSeries = new Platform
            {
                CatalogId = 9999,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes"
            };

            var result = Subject.AddSeries(newSeries);

            result.Should().BeSameAs(existing);
            Mocker.GetMock<IPlatformService>()
                  .Verify(s => s.AddSeries(It.IsAny<Platform>()), Times.Never());
        }

        [Test]
        public void should_resolve_to_primary_library_root_folder_when_importing_from_source_folder()
        {
            var sourcePath = @"C:\Downloads\Super Nintendo";
            var targetRoot = @"C:\Roms";

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(sourcePath))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(targetRoot))
                  .Returns(true);

            Mocker.GetMock<IRootFolderService>()
                  .Setup(r => r.All())
                  .Returns(new List<RootFolder> { new RootFolder { Id = 1, Path = targetRoot } });

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Platform>>()))
                  .Returns<List<Platform>>(list => list);

            GivenValidSeries(1005);
            GivenValidPath();

            var newSeries = new Platform
            {
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                Path = sourcePath,
                Language = Language.English
            };

            var added = Subject.AddSeries(new List<Platform> { newSeries });

            added.Should().ContainSingle();
            added[0].Path.Should().Be(Path.Combine(targetRoot, _fakeSeries.Title));
            added[0].RootFolderPath.Should().Be(targetRoot);
        }

        [Test]
        public void should_leave_platform_in_place_when_import_mode_is_leave()
        {
            var sourcePath = @"C:\Downloads\Super Nintendo";
            var targetRoot = @"C:\Roms";

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(sourcePath))
                  .Returns(true);

            Mocker.GetMock<IRootFolderService>()
                  .Setup(r => r.All())
                  .Returns(new List<RootFolder> { new RootFolder { Id = 1, Path = targetRoot } });

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Platform>>()))
                  .Returns<List<Platform>>(list => list);

            GivenValidSeries(1005);
            GivenValidPath();

            var newSeries = new Platform
            {
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                Path = sourcePath,
                Language = Language.English,
                AddOptions = new AddPlatformOptions
                {
                    ImportMode = "leave"
                }
            };

            var added = Subject.AddSeries(new List<Platform> { newSeries });

            added.Should().ContainSingle();
            added[0].Path.Should().Be(sourcePath);
        }

        [Test]
        public void should_use_explicit_root_folder_path_when_specified_on_import()
        {
            var sourcePath = @"C:\Downloads\Super Nintendo";
            var targetRoot = @"D:\Games\Nintendo";

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(sourcePath))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(targetRoot))
                  .Returns(true);

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Platform>>()))
                  .Returns<List<Platform>>(list => list);

            GivenValidSeries(1005);
            GivenValidPath();

            var newSeries = new Platform
            {
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                Path = sourcePath,
                RootFolderPath = targetRoot,
                Language = Language.English
            };

            var added = Subject.AddSeries(new List<Platform> { newSeries });

            added.Should().ContainSingle();
            added[0].Path.Should().Be(Path.Combine(targetRoot, _fakeSeries.Title));
            added[0].RootFolderPath.Should().Be(targetRoot);
        }

        [Test]
        public void should_create_platform_bios_and_monitored_region_folders_with_normalized_separators()
        {
            var rootFolder = @"C:\Test\ROMs".AsOsAgnostic();
            var expectedPlatformPath = Path.Combine(rootFolder, "Nintendo", "Nintendo Entertainment System");

            _fakeSeries.Seasons = new List<Region>
            {
                new Region { SeasonNumber = 1, Title = "USA", Monitored = true },
                new Region { SeasonNumber = 2, Title = "Europe", Monitored = false }
            };

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetSeriesFolder(It.IsAny<Platform>(), null))
                  .Returns("Nintendo/Nintendo Entertainment System");

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetSeasonFolder(It.IsAny<Platform>(), 1, null))
                  .Returns("USA");

            Mocker.GetMock<IAddPlatformValidator>()
                  .Setup(s => s.Validate(It.IsAny<Platform>()))
                  .Returns(new ValidationResult());

            GivenValidSeries(1006);

            var newSeries = new Platform
            {
                CatalogId = 1006,
                RootFolderPath = rootFolder,
                Language = Language.English
            };

            var series = Subject.AddSeries(newSeries);

            series.Path.Should().Be(expectedPlatformPath);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(expectedPlatformPath), Times.Once());
            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(Path.Combine(expectedPlatformPath, "BIOS")), Times.Once());
            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(Path.Combine(expectedPlatformPath, "USA")), Times.Once());
            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(Path.Combine(expectedPlatformPath, "Europe")), Times.Never());
        }

        [Test]
        public void should_populate_library_information_before_importing_files_for_new_platform()
        {
            var sourcePath = @"C:\Downloads\Super Nintendo".AsOsAgnostic();
            var targetRoot = @"C:\Roms".AsOsAgnostic();
            var callOrder = new List<string>();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(sourcePath))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.FolderExists(targetRoot))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(d => d.GetFiles(sourcePath, true))
                  .Callback(() => callOrder.Add("ImportIncomingFiles"))
                  .Returns(Array.Empty<string>());

            Mocker.GetMock<IRootFolderService>()
                  .Setup(r => r.All())
                  .Returns(new List<RootFolder> { new RootFolder { Id = 1, Path = targetRoot } });

            Platform addedPlatform = null;
            ImportPlatformFilesCommand queuedImportCommand = null;

            Mocker.GetMock<IManageCommandQueue>()
                  .Setup(q => q.Push(It.IsAny<ImportPlatformFilesCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()))
                  .Callback<ImportPlatformFilesCommand, CommandPriority, CommandTrigger>((cmd, _, _) => queuedImportCommand = cmd);

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(42))
                  .Returns(() => addedPlatform);

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Platform>>()))
                  .Callback<List<Platform>>(list =>
                  {
                      callOrder.Add("AddSeries");
                      foreach (var item in list)
                      {
                          item.Id = 42;
                      }

                      addedPlatform = list.Count > 0 ? list[0] : null;
                  })
                  .Returns<List<Platform>>(list => list);

            Mocker.GetMock<IRefreshGameService>()
                  .Setup(r => r.RefreshGameInfo(It.IsAny<Platform>(), It.IsAny<List<Game>>()))
                  .Callback(() => callOrder.Add("RefreshGameInfo"));

            GivenValidSeries(1005);
            GivenValidPath();

            var newSeries = new Platform
            {
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                Path = sourcePath,
                Language = Language.English
            };

            var added = Subject.AddSeries(new List<Platform> { newSeries });

            added.Should().ContainSingle();
            queuedImportCommand.Should().NotBeNull();
            queuedImportCommand.PopulateLibraryInfo.Should().BeTrue();
            Subject.Execute(queuedImportCommand);

            callOrder.Should().ContainInOrder("AddSeries", "RefreshGameInfo", "ImportIncomingFiles");

            Mocker.GetMock<IRefreshGameService>()
                  .Verify(r => r.RefreshGameInfo(It.Is<Platform>(s => s.Id == 42), It.IsAny<List<Game>>()), Times.Once());
        }

        [Test]
        public void should_monitor_platform_when_add_options_monitor_is_set_to_non_none_status()
        {
            var newSeries = new Platform
            {
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                Path = @"C:\Test\SNES",
                Language = Language.English,
                Monitored = false,
                AddOptions = new AddPlatformOptions
                {
                    Monitor = MonitorTypes.DefaultRegion
                }
            };

            GivenValidSeries(1005);
            GivenValidPath();

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AddSeries(It.IsAny<Platform>()))
                  .Returns<Platform>(s => s);

            var added = Subject.AddSeries(newSeries);

            added.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_not_monitor_platform_when_add_options_monitor_is_none()
        {
            var newSeries = new Platform
            {
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                Path = @"C:\Test\SNES",
                Language = Language.English,
                Monitored = true,
                Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 2, Monitored = true }
                },
                AddOptions = new AddPlatformOptions
                {
                    Monitor = MonitorTypes.None
                }
            };

            GivenValidSeries(1005);
            GivenValidPath();

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AddSeries(It.IsAny<Platform>()))
                  .Returns<Platform>(s => s);

            var added = Subject.AddSeries(newSeries);

            added.Monitored.Should().BeFalse();
            added.Seasons.Should().OnlyContain(s => !s.Monitored);
        }

        [Test]
        public void should_extract_7z_archive_when_importing_platform_files()
        {
            const string tiny7zBase64 = "N3q8ryccAAMNfPnNEQAAAAAAAAB8AAAAAAAAAEtTMMAAJxFGq5zdckZaF5///c8gAAEEBgABCREABwsBAAEjAwEBBV0AAIAADAcACAoBVT5cEwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgBuAGUAcwAAABQKAQAmAGLi6X7dARIKAQAmAGLi6X7dARMKAQBx6mLi6X7dARUGAQAggLaBAAA=";

            var tempRoot = Path.Combine(Path.GetTempPath(), "controllarr_7z_import_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                var archivePath = Path.Combine(tempRoot, "NESCollection.7z");
                var destDir = Path.Combine(tempRoot, "Library", "Nintendo", "NES");
                Directory.CreateDirectory(destDir);
                File.WriteAllBytes(archivePath, Convert.FromBase64String(tiny7zBase64));

                var platform = new Platform
                {
                    Id = 101,
                    Title = "Nintendo Entertainment System",
                    CatalogId = 1001,
                    TitleSlug = "nes",
                    Path = destDir,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IPlatformService>()
                    .Setup(s => s.GetSeries(101))
                    .Returns(platform);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns<string>(Directory.Exists);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.CreateFolder(It.IsAny<string>()))
                    .Callback<string>(p => Directory.CreateDirectory(p));

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns<string>(File.Exists);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.SaveStream(It.IsAny<Stream>(), It.IsAny<string>()))
                    .Callback<Stream, string>((stream, targetPath) =>
                    {
                        var dir = Path.GetDirectoryName(targetPath);
                        if (!string.IsNullOrWhiteSpace(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }

                        using var outFs = File.Create(targetPath);
                        stream.CopyTo(outFs);
                    });

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                    .Returns<string, bool>((p, rec) => Directory.Exists(p)
                        ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                        : Array.Empty<string>());

                Subject.Execute(new ImportPlatformFilesCommand(101, new List<string> { archivePath }, populateLibraryInfo: false));

                var expectedExtractedRom = Path.Combine(destDir, "US", "TestGame (USA).nes");
                File.Exists(expectedExtractedRom).Should().BeTrue();
                File.ReadAllText(expectedExtractedRom).Should().Be("NESDATA");

                Mocker.GetMock<IManageCommandQueue>()
                    .Verify(q => q.Push(It.Is<RefreshPlatformCommand>(c => c.SeriesIds.Contains(101))), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_extract_nested_7z_and_zip_archives_recursively_when_importing_platform_files()
        {
            const string zipInside7zBase64 = "N3q8ryccAAMNsEr9WwAAAAAAAAB9AAAAAAAAAOCPeRUAKBK8YCiX1V06UEW0+OYC1yWvWPLyRREzfeYMUgGmbGRjSdAMCxi/KBBYRNWD/rgXmMmVgMi9VVg19GSxuw2QUnBpCUzbBjDxLf76cHt0rzFF5DNRvzn+AOkAAQQGAAEJWwAHCwEAASMDAQEFXQAAgAAMgI8ACAoBKGeMlwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgB6AGkAcAAAABQKAQBzTZX/H4DdARIKAQArkZP/H4DdARMKAQDZXpb/H4DdARUGAQAggLaBAAA=";

            var tempRoot = Path.Combine(Path.GetTempPath(), "controllarr_nested_7z_import_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                var inner7zPath = Path.Combine(tempRoot, "inner_pack.7z");
                File.WriteAllBytes(inner7zPath, Convert.FromBase64String(zipInside7zBase64));

                var outerZipPath = Path.Combine(tempRoot, "NESNested.zip");
                using (var outerZip = ZipFile.Open(outerZipPath, ZipArchiveMode.Create))
                {
                    outerZip.CreateEntryFromFile(inner7zPath, "USA/inner_pack.7z");
                }

                File.Delete(inner7zPath);

                var destDir = Path.Combine(tempRoot, "Library", "Nintendo", "NES");
                Directory.CreateDirectory(destDir);

                var platform = new Platform
                {
                    Id = 102,
                    Title = "Nintendo Entertainment System",
                    CatalogId = 1001,
                    TitleSlug = "nes",
                    Path = destDir,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IPlatformService>()
                    .Setup(s => s.GetSeries(102))
                    .Returns(platform);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns<string>(Directory.Exists);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.CreateFolder(It.IsAny<string>()))
                    .Callback<string>(p => Directory.CreateDirectory(p));

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns<string>(File.Exists);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.SaveStream(It.IsAny<Stream>(), It.IsAny<string>()))
                    .Callback<Stream, string>((stream, targetPath) =>
                    {
                        var dir = Path.GetDirectoryName(targetPath);
                        if (!string.IsNullOrWhiteSpace(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }

                        using var outFs = File.Create(targetPath);
                        stream.CopyTo(outFs);
                    });

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.DeleteFile(It.IsAny<string>()))
                    .Callback<string>(p =>
                    {
                        if (File.Exists(p))
                        {
                            File.Delete(p);
                        }
                    });

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                    .Returns<string, bool>((p, rec) => Directory.Exists(p)
                        ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                        : Array.Empty<string>());

                Mocker.GetMock<NzbDrone.Core.Dat.IDatCacheService>()
                    .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                    .Returns(new NzbDrone.Core.Dat.DatEntryWithPlatform
                    {
                        PlatformSlug = "nes",
                        DatEntry = new NzbDrone.Core.Dat.DatEntry { GameName = "TestGame (USA)" }
                    });

                Subject.Execute(new ImportPlatformFilesCommand(102, new List<string> { outerZipPath }, populateLibraryInfo: false));

                var expectedExtractedRom = Path.Combine(destDir, "US", "TestGame (USA).nes");
                File.Exists(expectedExtractedRom).Should().BeTrue();
                File.ReadAllText(expectedExtractedRom).Should().Be("NESDATA");
                Directory.GetFiles(destDir, "*.7z", SearchOption.AllDirectories).Should().BeEmpty();
                Directory.GetFiles(destDir, "*.zip", SearchOption.AllDirectories).Should().BeEmpty();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_skip_duplicate_incoming_rom_and_route_cross_platform_rom_to_library_platform()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"controllarr_add_route_{Guid.NewGuid():N}");
            var incomingDir = Path.Combine(tempRoot, "incoming");
            var gbDir = Path.Combine(tempRoot, "Nintendo", "Game Boy");
            var gbcDir = Path.Combine(tempRoot, "Nintendo", "Game Boy Color");
            Directory.CreateDirectory(incomingDir);
            Directory.CreateDirectory(gbDir);
            Directory.CreateDirectory(gbcDir);

            try
            {
                var dupBytes = new byte[] { 10, 20, 30, 40 };
                var gbcBytes = new byte[] { 50, 60, 70, 80 };
                var dupRomPath = Path.Combine(incomingDir, "Tetris (USA).gb");
                var gbcRomPath = Path.Combine(incomingDir, "Harvest Moon 2 GBC (USA).gbc");
                File.WriteAllBytes(dupRomPath, dupBytes);
                File.WriteAllBytes(gbcRomPath, gbcBytes);

                var dupHashes = NzbDrone.Core.MediaFiles.LibraryImport.UnmanagedDiskScanner.ComputeFileOrArchiveHashes(dupRomPath);
                var gbcHashes = NzbDrone.Core.MediaFiles.LibraryImport.UnmanagedDiskScanner.ComputeFileOrArchiveHashes(gbcRomPath);

                var gbSeries = new Platform
                {
                    Id = 201,
                    Title = "Nintendo Game Boy",
                    TitleSlug = "gb",
                    Path = gbDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                var gbcSeries = new Platform
                {
                    Id = 202,
                    Title = "Nintendo Game Boy Color",
                    TitleSlug = "gbc",
                    Path = gbcDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IPlatformService>()
                    .Setup(s => s.GetSeries(201))
                    .Returns(gbSeries);
                Mocker.GetMock<IPlatformService>()
                    .Setup(s => s.GetAllSeries())
                    .Returns(new List<Platform> { gbSeries, gbcSeries });

                Mocker.GetMock<NzbDrone.Core.MediaFiles.IMediaFileService>()
                    .Setup(m => m.GetFilesBySeries(201))
                    .Returns(new List<NzbDrone.Core.MediaFiles.RomFile>
                    {
                        new NzbDrone.Core.MediaFiles.RomFile
                        {
                            PlatformId = 201,
                            RelativePath = "US/Tetris.gb",
                            ReleaseHash = dupHashes["SHA-1"]
                        }
                    });
                Mocker.GetMock<NzbDrone.Core.MediaFiles.IMediaFileService>()
                    .Setup(m => m.GetFilesBySeries(202))
                    .Returns(new List<NzbDrone.Core.MediaFiles.RomFile>());

                Mocker.GetMock<NzbDrone.Core.Dat.IDatCacheService>()
                    .Setup(d => d.FindPlatformByHash(gbcHashes["CRC32"], gbcHashes["SHA-1"], gbcHashes["MD5"], gbcHashes["SHA-256"], It.IsAny<string>()))
                    .Returns(new NzbDrone.Core.Dat.DatEntryWithPlatform
                    {
                        PlatformSlug = "gbc",
                        DatFile = new NzbDrone.Core.Dat.DatFile { Id = 1, Name = "Nintendo - Game Boy Color (No-Intro)" },
                        DatEntry = new NzbDrone.Core.Dat.DatEntry { GameName = "Harvest Moon 2 GBC (USA)" }
                    });

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.CreateFolder(It.IsAny<string>()))
                    .Callback<string>(p => Directory.CreateDirectory(p));
                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                    .Callback<string, string, bool>((src, dst, _) =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Move(src, dst);
                    });
                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                    .Returns<string, bool>((p, rec) => Directory.Exists(p)
                        ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                        : Array.Empty<string>());

                Subject.Execute(new ImportPlatformFilesCommand(201, new List<string> { incomingDir }, populateLibraryInfo: false));

                File.Exists(Path.Combine(gbDir, "US", "Tetris (USA).gb")).Should().BeFalse();
                File.Exists(dupRomPath).Should().BeTrue();
                File.Exists(Path.Combine(gbcDir, "US", "Harvest Moon 2 GBC (USA).gbc")).Should().BeTrue();

                Mocker.GetMock<NzbDrone.Core.Messaging.Commands.IManageCommandQueue>()
                    .Verify(
                        q => q.Push(
                            It.Is<NzbDrone.Core.Platforms.Commands.RefreshPlatformCommand>(c => c.SeriesIds.Contains(201) && c.SeriesIds.Contains(202)),
                            It.IsAny<NzbDrone.Core.Messaging.Commands.CommandPriority>(),
                            It.IsAny<NzbDrone.Core.Messaging.Commands.CommandTrigger>()),
                        Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_skip_within_batch_duplicate_roms_when_importing_incoming_folder()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"controllarr_batch_dup_{Guid.NewGuid():N}");
            var incomingDir = Path.Combine(tempRoot, "incoming");
            var nesDir = Path.Combine(tempRoot, "Nintendo", "NES");
            Directory.CreateDirectory(incomingDir);
            Directory.CreateDirectory(nesDir);

            try
            {
                var romBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
                var rom1 = Path.Combine(incomingDir, "Super Mario Bros (USA).nes");
                var rom2 = Path.Combine(incomingDir, "Super Mario Bros (USA) (Copy).nes");
                File.WriteAllBytes(rom1, romBytes);
                File.WriteAllBytes(rom2, romBytes);

                var nesSeries = new Platform
                {
                    Id = 301,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = nesDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(301)).Returns(nesSeries);
                Mocker.GetMock<NzbDrone.Core.Dat.IDatCacheService>()
                    .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                    .Returns(new NzbDrone.Core.Dat.DatEntryWithPlatform
                    {
                        PlatformSlug = "nes",
                        DatEntry = new NzbDrone.Core.Dat.DatEntry { GameName = "Super Mario Bros (USA)" }
                    });
                Mocker.GetMock<NzbDrone.Core.MediaFiles.IMediaFileService>()
                    .Setup(m => m.GetFilesBySeries(301))
                    .Returns(new List<NzbDrone.Core.MediaFiles.RomFile>());
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                    .Callback<string, string, bool>((src, dst, _) =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Move(src, dst);
                    });
                Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                    .Returns<string, bool>((p, rec) => Directory.Exists(p)
                        ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                        : Array.Empty<string>());

                Subject.Execute(new ImportPlatformFilesCommand(301, new List<string> { incomingDir }, populateLibraryInfo: false));

                var importedFiles = Directory.GetFiles(nesDir, "*.nes", SearchOption.AllDirectories);
                importedFiles.Should().ContainSingle();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_skip_corrupt_or_hashless_archive_when_importing_incoming_folder()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"controllarr_corrupt_imp_{Guid.NewGuid():N}");
            var incomingDir = Path.Combine(tempRoot, "incoming");
            var nesDir = Path.Combine(tempRoot, "Nintendo", "NES");
            Directory.CreateDirectory(incomingDir);
            Directory.CreateDirectory(nesDir);

            try
            {
                var corruptZip = Path.Combine(incomingDir, "BrokenGame (USA).zip");
                File.WriteAllBytes(corruptZip, new byte[] { 0x50, 0x4B, 0x03, 0x04, 0xFF, 0x00 });

                var nesSeries = new Platform
                {
                    Id = 302,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = nesDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "zip"
                };

                Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(302)).Returns(nesSeries);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                    .Callback<string, string, bool>((src, dst, _) =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Move(src, dst);
                    });
                Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                    .Returns<string, bool>((p, rec) => Directory.Exists(p)
                        ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                        : Array.Empty<string>());

                Subject.Execute(new ImportPlatformFilesCommand(302, new List<string> { incomingDir }, populateLibraryInfo: false));

                Directory.GetFiles(nesDir, "*", SearchOption.AllDirectories).Should().BeEmpty();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_skip_duplicate_rom_entries_when_extracting_archive()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"controllarr_arch_dup_{Guid.NewGuid():N}");
            var nesDir = Path.Combine(tempRoot, "Nintendo", "NES");
            Directory.CreateDirectory(tempRoot);
            Directory.CreateDirectory(nesDir);

            try
            {
                var archivePath = Path.Combine(tempRoot, "NESCollection.zip");
                var romBytes = new byte[] { 11, 22, 33, 44, 55, 66 };
                using (var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create))
                {
                    var e1 = zip.CreateEntry("Game A (USA).nes");
                    using (var s1 = e1.Open())
                    {
                        s1.Write(romBytes, 0, romBytes.Length);
                    }

                    var e2 = zip.CreateEntry("Game A (USA) (Duplicate).nes");
                    using (var s2 = e2.Open())
                    {
                        s2.Write(romBytes, 0, romBytes.Length);
                    }
                }

                var nesSeries = new Platform
                {
                    Id = 303,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = nesDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(303)).Returns(nesSeries);
                Mocker.GetMock<NzbDrone.Core.Dat.IDatCacheService>()
                    .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                    .Returns(new NzbDrone.Core.Dat.DatEntryWithPlatform
                    {
                        PlatformSlug = "nes",
                        DatEntry = new NzbDrone.Core.Dat.DatEntry { GameName = "Game A (USA)" }
                    });
                Mocker.GetMock<NzbDrone.Core.MediaFiles.IMediaFileService>()
                    .Setup(m => m.GetFilesBySeries(303))
                    .Returns(new List<NzbDrone.Core.MediaFiles.RomFile>());
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.SaveStream(It.IsAny<Stream>(), It.IsAny<string>()))
                    .Callback<Stream, string>((stream, targetPath) =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                        using var outFs = File.Create(targetPath);
                        stream.CopyTo(outFs);
                    });
                Mocker.GetMock<IDiskProvider>().Setup(d => d.DeleteFile(It.IsAny<string>()))
                    .Callback<string>(p =>
                    {
                        if (File.Exists(p))
                        {
                            File.Delete(p);
                        }
                    });
                Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                    .Returns<string, bool>((p, rec) => Directory.Exists(p)
                        ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                        : Array.Empty<string>());

                Subject.Execute(new ImportPlatformFilesCommand(303, new List<string> { archivePath }, populateLibraryInfo: false));

                var extractedRoms = Directory.GetFiles(nesDir, "*.nes", SearchOption.AllDirectories);
                extractedRoms.Should().ContainSingle();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_skip_unverified_rom_not_in_dat_cache_when_importing_incoming_folder()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"controllarr_unverified_{Guid.NewGuid():N}");
            var incomingDir = Path.Combine(tempRoot, "incoming");
            var nesDir = Path.Combine(tempRoot, "Nintendo", "NES");
            Directory.CreateDirectory(incomingDir);
            Directory.CreateDirectory(nesDir);

            try
            {
                var unknownRom = Path.Combine(incomingDir, "UnknownHack (USA).nes");
                File.WriteAllBytes(unknownRom, new byte[] { 9, 8, 7, 6, 5, 4, 3, 2 });

                var nesSeries = new Platform
                {
                    Id = 304,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = nesDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(304)).Returns(nesSeries);
                Mocker.GetMock<NzbDrone.Core.Dat.IDatCacheService>()
                    .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                    .Returns((NzbDrone.Core.Dat.DatEntryWithPlatform)null);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                    .Returns<string, bool>((p, rec) => Directory.Exists(p)
                        ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                        : Array.Empty<string>());

                Subject.Execute(new ImportPlatformFilesCommand(304, new List<string> { incomingDir }, populateLibraryInfo: false));

                Directory.GetFiles(nesDir, "*", SearchOption.AllDirectories).Should().BeEmpty();
                File.Exists(unknownRom).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }
    }
}
