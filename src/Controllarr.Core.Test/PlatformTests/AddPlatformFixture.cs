using System;
using System.Collections.Generic;
using System.IO;
using Controllarr.Common.Disk;
using Controllarr.Core.Exceptions;
using Controllarr.Core.Languages;
using Controllarr.Core.MetadataSource;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests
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
        }

        private void GivenValidSeries(int catalogId)
        {
            Mocker.GetMock<IProvidePlatformInfo>()
                  .Setup(s => s.GetSeriesInfo(catalogId, Language.English, It.IsAny<string>()))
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
        public void should_return_existing_platform_if_already_added_by_catalog_id()
        {
            var existing = new Platform { Id = 42, Title = "Nintendo 3DS", CatalogId = 1045, TitleSlug = "3ds" };
            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByCatalogId(1045))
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
        public void should_return_existing_platform_without_readding_when_importing_list_containing_existing_platform()
        {
            var existing = new Platform { Id = 42, Title = "Nintendo Game Boy", CatalogId = 1007, TitleSlug = "gb", Path = @"C:\Games\Game Boy" };
            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AllPlatformCatalogIds())
                  .Returns(new Dictionary<int, int> { { 42, 1007 } });

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.FindByCatalogId(1007))
                  .Returns(existing);

            var incoming = new Platform
            {
                CatalogId = 1007,
                Title = "Nintendo Game Boy",
                TitleSlug = "gb",
                Path = @"C:\Games\Game Boy"
            };

            var results = Subject.AddSeries(new List<Platform> { incoming });

            results.Should().ContainSingle();
            results[0].Should().BeSameAs(existing);

            Mocker.GetMock<IPlatformService>()
                  .Verify(s => s.AddSeries(It.IsAny<List<Platform>>()), Times.Never());
            Mocker.GetMock<IPlatformService>()
                  .Verify(s => s.AddSeries(It.IsAny<Platform>()), Times.Never());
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
        public void should_resolve_default_root_folder_when_adding_platform_list_without_path_or_root_folder()
        {
            var targetRoot = @"C:\Roms";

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
                Language = Language.English
            };

            var added = Subject.AddSeries(new List<Platform> { newSeries });

            added.Should().ContainSingle();
            added[0].Path.Should().Be(Path.Combine(targetRoot, _fakeSeries.Title));
            added[0].RootFolderPath.Should().Be(targetRoot);
        }

        [Test]
        public void should_preserve_explicit_path_when_provided_on_platform_add()
        {
            var explicitPath = @"D:\Custom\Super Nintendo";

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Platform>>()))
                  .Returns<List<Platform>>(list => list);

            GivenValidSeries(1005);
            GivenValidPath();

            var newSeries = new Platform
            {
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                Path = explicitPath,
                Language = Language.English
            };

            var added = Subject.AddSeries(new List<Platform> { newSeries });

            added.Should().ContainSingle();
            added[0].Path.Should().Be(explicitPath);
        }

        [Test]
        public void should_create_platform_bios_and_monitored_region_folders_with_normalized_separators()
        {
            var rootFolder = @"C:\Test\ROMs".AsOsAgnostic();
            var expectedPlatformPath = Path.Combine(rootFolder, "Nintendo", "Nintendo Entertainment System");

            _fakeSeries.Seasons = new List<Region>
            {
                new Region { RegionNumber = 1, Title = "USA", Monitored = true },
                new Region { RegionNumber = 2, Title = "Europe", Monitored = false }
            };

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetSeriesFolder(It.IsAny<Platform>(), null))
                  .Returns("Nintendo/Nintendo Entertainment System");

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetRegionFolder(It.IsAny<Platform>(), 1, null))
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
                    new Region { RegionNumber = 1, Monitored = true },
                    new Region { RegionNumber = 2, Monitored = true }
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
    }
}
