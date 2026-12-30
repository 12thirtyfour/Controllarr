using System;
using System.IO;
using Controllarr.Api.V5.Settings;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.Configuration;
using Controllarr.Test.Common;
using FluentAssertions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NUnit.Framework;
using V3MediaCoverController = Controllarr.Api.V3.MediaCovers.MediaCoverController;
using V5MediaCoverController = Controllarr.Api.V5.MediaCovers.MediaCoverController;

namespace Controllarr.Api.Test.v5.Settings
{
    [TestFixture]
    public class SecurityAndSettingsFixture : TestBase
    {
        [Test]
        public void should_map_auto_download_required_bios_and_console_region_in_v5_settings()
        {
            var configService = new Mock<IConfigService>();
            configService.Setup(c => c.AutoDownloadRequiredBios).Returns(true);
            configService.Setup(c => c.ConsoleRegion).Returns("JP");

            var configFileProvider = new Mock<IConfigFileProvider>();
            configFileProvider.Setup(c => c.Theme).Returns("snes");

            var mediaResource = MediaManagementConfigResourceMapper.ToResource(configService.Object);
            var uiResource = UiSettingsResourceMapper.ToResource(configFileProvider.Object, configService.Object);

            mediaResource.AutoDownloadRequiredBios.Should().BeTrue();
            uiResource.ConsoleRegion.Should().Be("JP");
        }

        [TestCase("../secret.jpg")]
        [TestCase("..\\secret.jpg")]
        [TestCase("sub/folder.jpg")]
        [TestCase("..")]
        public void should_reject_path_traversal_in_v3_and_v5_mediacover_controllers(string filename)
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "controllarr_mc_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                var appFolder = new Mock<IAppFolderInfo>();
                appFolder.Setup(a => a.AppDataFolder).Returns(tempRoot);
                var diskProvider = new Mock<IDiskProvider>();

                var v3 = new V3MediaCoverController(appFolder.Object, diskProvider.Object);
                var v5 = new V5MediaCoverController(appFolder.Object, diskProvider.Object);

                v3.GetMediaCover(1, filename).Should().BeOfType<NotFoundResult>();
                v5.GetMediaCover(1, filename).Result.Should().BeOfType<NotFound>();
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
