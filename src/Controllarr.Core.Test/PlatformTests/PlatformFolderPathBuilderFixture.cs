using System.IO;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests
{
    [TestFixture]
    public class PlatformFolderPathBuilderFixture : CoreTest<SeriesPathBuilder>
    {
        private Platform _series;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateNew()
                                     .With(s => s.Title = "Series Title")
                                     .With(s => s.Path = @"C:\Test\TV\Series.Title".AsOsAgnostic())
                                     .With(s => s.RootFolderPath = null)
                                     .Build();
        }

        public void GivenSeriesFolderName(string name)
        {
            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetSeriesFolder(_series, null))
                  .Returns(name);
        }

        public void GivenExistingRootFolder(string rootFolder)
        {
            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                  .Returns(rootFolder);
        }

        [Test]
        public void should_create_new_series_path()
        {
            var rootFolder = @"C:\Test\TV2".AsOsAgnostic();

            GivenSeriesFolderName(_series.Title);
            _series.RootFolderPath = rootFolder;

            Subject.BuildPath(_series, false).Should().Be(Path.Combine(rootFolder, _series.Title));
        }

        [Test]
        public void should_reuse_existing_relative_folder_name()
        {
            var folderName = Path.GetFileName(_series.Path);
            var rootFolder = @"C:\Test\TV2".AsOsAgnostic();

            GivenExistingRootFolder(Path.GetDirectoryName(_series.Path));
            GivenSeriesFolderName(_series.Title);
            _series.RootFolderPath = rootFolder;

            Subject.BuildPath(_series, true).Should().Be(Path.Combine(rootFolder, folderName));
        }

        [Test]
        public void should_reuse_existing_relative_folder_structure()
        {
            var existingRootFolder = @"C:\Test\TV".AsOsAgnostic();
            var existingRelativePath = @"S\Series.Title";
            var rootFolder = @"C:\Test\TV2".AsOsAgnostic();

            GivenExistingRootFolder(existingRootFolder);
            GivenSeriesFolderName(_series.Title);
            _series.RootFolderPath = rootFolder;
            _series.Path = Path.Combine(existingRootFolder, existingRelativePath);

            Subject.BuildPath(_series, true).Should().Be(Path.Combine(rootFolder, existingRelativePath));
        }

        [Test]
        public void should_use_built_path_for_new_series()
        {
            var rootFolder = @"C:\Test\TV2".AsOsAgnostic();

            GivenSeriesFolderName(_series.Title);
            _series.RootFolderPath = rootFolder;
            _series.Path = null;

            Subject.BuildPath(_series, true).Should().Be(Path.Combine(rootFolder, _series.Title));
        }
    }
}
