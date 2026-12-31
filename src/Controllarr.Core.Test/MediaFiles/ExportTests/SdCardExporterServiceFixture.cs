using System.Collections.Generic;
using System.IO;
using Controllarr.Common.Disk;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Export;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.ExportTests
{
    [TestFixture]
    public class SdCardExporterServiceFixture
    {
        private Mock<IDiskProvider> _diskProvider;
        private Mock<IDiscCompressionService> _discCompressionService;
        private SdCardExporterService _subject;

        [SetUp]
        public void Setup()
        {
            _diskProvider = new Mock<IDiskProvider>();
            _discCompressionService = new Mock<IDiscCompressionService>();
            _subject = new SdCardExporterService(
                _diskProvider.Object,
                LogManager.GetCurrentClassLogger(),
                _discCompressionService.Object);
        }

        [TestCase(SdCardDeviceProfile.OnionOS, "SNES", "Super Mario World", "Super Mario World.sfc", "Roms", "SFC", "Super Mario World.sfc")]
        [TestCase(SdCardDeviceProfile.GarlicOS, "Game Boy Advance", "Metroid Fusion", "Metroid Fusion.gba", "Roms", "GBA", "Metroid Fusion.gba")]
        [TestCase(SdCardDeviceProfile.AnaloguePocket, "SNES", "Chrono Trigger", "Chrono Trigger.sfc", "Assets", "snes", "Chrono Trigger.sfc")]
        [TestCase(SdCardDeviceProfile.MiSTer, "Genesis", "Sonic the Hedgehog", "Sonic the Hedgehog.md", "games", "Genesis", "Sonic the Hedgehog.md")]
        [TestCase(SdCardDeviceProfile.RetroArch, "SNES", "EarthBound", "EarthBound.sfc", "downloads", "SNES", "EarthBound.sfc")]
        [TestCase(SdCardDeviceProfile.Batocera, "Genesis", "Streets of Rage 2", "Streets of Rage 2.md", "roms", "megadrive", "Streets of Rage 2.md")]
        [TestCase(SdCardDeviceProfile.ArkOS, "PlayStation", "Castlevania", "Castlevania.chd", "roms", "psx", "Castlevania.chd")]
        [TestCase(SdCardDeviceProfile.EmulationStation, "SNES", "Super Metroid", "Super Metroid.sfc", "ROMs", "snes", "Super Metroid.sfc")]
        [TestCase(SdCardDeviceProfile.EverDrive, "SNES", "F-Zero", "F-Zero.sfc", "SNES", "A-F", "F-Zero.sfc")]
        [TestCase(SdCardDeviceProfile.FXPakPro, "SNES", "Star Fox", "Star Fox.sfc", "sd2snes", "N-S", "Star Fox.sfc")]
        [TestCase(SdCardDeviceProfile.TwilightMenu, "Nintendo DS", "Mario Kart DS", "Mario Kart DS.nds", "roms", "nds", "Mario Kart DS.nds")]
        [TestCase(SdCardDeviceProfile.XStation, "PlayStation", "Metal Gear Solid", "Metal Gear Solid.chd", "00xstation", "G-M", "Metal Gear Solid.chd")]
        [TestCase(SdCardDeviceProfile.SwissGameCube, "GameCube", "Luigi's Mansion", "Luigis Mansion.rvz", "games", "G-M", "Luigis Mansion.rvz")]
        [TestCase(SdCardDeviceProfile.Fenrir, "Sega Saturn", "Panzer Dragoon Saga", "Panzer Dragoon Saga.chd", "saturn", "N-S", "Panzer Dragoon Saga.chd")]
        [TestCase(SdCardDeviceProfile.GDEMU, "Dreamcast", "Soulcalibur", "Soulcalibur.chd", "GDEMU", "N-S", "Soulcalibur.chd")]
        public void should_build_device_specific_relative_path(
            SdCardDeviceProfile profile,
            string platformFolder,
            string gameTitle,
            string fileName,
            string expectedRootSegment,
            string expectedSecondSegment,
            string expectedLeaf)
        {
            var relativePath = _subject.BuildDeviceRelativePath(profile, platformFolder, gameTitle, fileName);

            relativePath.Should().StartWith(Path.Combine(expectedRootSegment, expectedSecondSegment));
            relativePath.Should().EndWith(expectedLeaf);
        }

        [Test]
        public void should_keep_files_as_is_when_format_optimization_is_not_opted_in()
        {
            var plan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.MiSTer,
                "SNES",
                "Super Mario World",
                "Super Mario World.sfc",
                optimizeFormatsForDevice: false);

            plan.Transformation.Should().Be(SdCardFormatTransformation.CopyAsIs);
            plan.RelativeDestinationPath.Should().Be(Path.Combine("games", "SNES", "N-S", "Super Mario World.sfc"));
        }

        [Test]
        public void should_zip_cartridge_roms_and_use_chd_on_mister_when_opted_in()
        {
            var snesPlan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.MiSTer,
                "SNES",
                "Super Mario World",
                "Super Mario World.sfc",
                optimizeFormatsForDevice: true);

            snesPlan.Transformation.Should().Be(SdCardFormatTransformation.ZipSingleRom);
            snesPlan.RelativeDestinationPath.Should().Be(Path.Combine("games", "SNES", "N-S", "Super Mario World.zip"));

            var segaCdPlan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.MiSTer,
                "Sega CD",
                "Sonic CD",
                "Sonic CD.cue",
                optimizeFormatsForDevice: true);

            segaCdPlan.Transformation.Should().Be(SdCardFormatTransformation.CompressDiscToChd);
            segaCdPlan.RelativeDestinationPath.Should().Be(Path.Combine("games", "MegaCD", "N-S", "Sonic CD", "Sonic CD.chd"));
        }

        [Test]
        public void should_convert_chd_to_cue_bin_for_flashcarts_and_odes_that_do_not_support_chd_when_opted_in()
        {
            var everDriveSegaCdPlan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.EverDrive,
                "Sega CD",
                "Sonic CD",
                "Sonic CD.chd",
                optimizeFormatsForDevice: true);

            everDriveSegaCdPlan.Transformation.Should().Be(SdCardFormatTransformation.ConvertChdToCueBin);
            everDriveSegaCdPlan.RelativeDestinationPath.Should().Be(Path.Combine("Sega CD", "N-S", "Sonic CD", "Sonic CD.cue"));

            var xStationPlan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.XStation,
                "PlayStation",
                "Final Fantasy VII",
                "Final Fantasy VII.chd",
                optimizeFormatsForDevice: true);

            xStationPlan.Transformation.Should().Be(SdCardFormatTransformation.ConvertChdToCueBin);
            xStationPlan.RelativeDestinationPath.Should().Be(Path.Combine("00xstation", "A-F", "Final Fantasy VII", "Final Fantasy VII.cue"));
        }

        [Test]
        public void should_extract_zip_for_flashcarts_and_analogue_pocket_when_opted_in()
        {
            var pocketPlan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.AnaloguePocket,
                "SNES",
                "Chrono Trigger",
                "Chrono Trigger.zip",
                optimizeFormatsForDevice: true);

            pocketPlan.Transformation.Should().Be(SdCardFormatTransformation.ExtractZipToRawRom);
            pocketPlan.RelativeDestinationPath.Should().Be(Path.Combine("Assets", "snes", "common", "A-F", "Chrono Trigger.sfc"));
        }

        [Test]
        public void should_return_complete_supported_profile_catalog()
        {
            var profiles = _subject.GetSupportedProfiles();

            profiles.Should().Contain(p => p.Profile == SdCardDeviceProfile.MiSTer && p.SupportsZipPerRom && p.SupportsChdForOpticalDiscs);
            profiles.Should().Contain(p => p.Profile == SdCardDeviceProfile.RetroArch && p.SupportsZipPerRom && p.SupportsChdForOpticalDiscs);
            profiles.Should().Contain(p => p.Profile == SdCardDeviceProfile.EverDrive && !p.SupportsChdForOpticalDiscs && !p.SupportsZipPerRom);
            profiles.Should().Contain(p => p.Profile == SdCardDeviceProfile.AnaloguePocket && !p.SupportsZipPerRom);
        }

        [Test]
        public void should_invoke_chd_decompression_when_exporting_sega_cd_chd_to_everdrive_with_optimization_opted_in()
        {
            var sourceChd = Path.Combine("C:", "Library", "Sega", "Sega CD", "Sonic CD (USA).chd");
            var mountPath = Path.Combine("E:", "EverDrive");
            var expectedDestFolder = Path.Combine(mountPath, "Sega CD", "US", "N-S", "Sonic CD");
            var expectedCueOut = Path.Combine(expectedDestFolder, "Sonic CD (USA).cue");

            _diskProvider.Setup(d => d.FileExists(sourceChd)).Returns(true);
            _diskProvider.Setup(d => d.FolderExists(expectedDestFolder)).Returns(false);
            _discCompressionService
                .Setup(c => c.DecompressDisc(sourceChd, expectedDestFolder, out expectedCueOut, "Sonic CD (USA)"))
                .Returns(true);

            var result = _subject.ExportToSdCard(
                SdCardDeviceProfile.EverDrive,
                mountPath,
                new List<SdCardExportItem>
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = sourceChd,
                        PlatformFolder = "Sega CD",
                        GameTitle = "Sonic CD"
                    }
                },
                overwrite: true,
                optimizeFormatsForDevice: true);

            result.ExportedCount.Should().Be(1);
            result.AppliedTransformations.Should().ContainSingle().Which.Should().Be(SdCardFormatTransformation.ConvertChdToCueBin);
            result.DestinationPaths.Should().ContainSingle().Which.Should().Be(expectedCueOut);
        }

        [Test]
        public void should_copy_platform_media_assets_and_gamelist_xml_during_export()
        {
            var sourcePlatformDir = Path.Combine("C:", "Library", "SNES");
            var sourceRomPath = Path.Combine(sourcePlatformDir, "Super Mario World.sfc");
            var sourceMediaBox2dDir = Path.Combine(sourcePlatformDir, "media", "box2d");
            var sourceBox2dFile = Path.Combine(sourceMediaBox2dDir, "Super Mario World.png");
            var sourceGamelistPath = Path.Combine(sourcePlatformDir, "gamelist.xml");

            var mountPath = Path.Combine("E:", "ExportSD");
            var targetPlatformDir = Path.Combine(mountPath, "roms", "snes");
            var targetMediaBox2dDir = Path.Combine(targetPlatformDir, "media", "box2d");
            var targetBox2dFile = Path.Combine(targetMediaBox2dDir, "Super Mario World.png");
            var targetGamelistPath = Path.Combine(targetPlatformDir, "gamelist.xml");

            _diskProvider.Setup(d => d.FileExists(sourceRomPath)).Returns(true);
            _diskProvider.Setup(d => d.FolderExists(sourceMediaBox2dDir)).Returns(true);
            _diskProvider.Setup(d => d.GetFiles(sourceMediaBox2dDir, false)).Returns(new[] { sourceBox2dFile });
            _diskProvider.Setup(d => d.FileExists(sourceGamelistPath)).Returns(true);

            var result = _subject.ExportToSdCard(
                SdCardDeviceProfile.Batocera,
                mountPath,
                new List<SdCardExportItem>
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = sourceRomPath,
                        PlatformFolder = "SNES",
                        GameTitle = "Super Mario World"
                    }
                },
                overwrite: true);

            result.ExportedCount.Should().Be(1);
            result.ExportedMediaAssetCount.Should().Be(1);
            result.ExportedMediaPaths.Should().Contain(targetBox2dFile);
            result.ExportedMediaPaths.Should().Contain(targetGamelistPath);

            _diskProvider.Verify(d => d.CopyFile(sourceRomPath, It.IsAny<string>(), true), Times.Once);
            _diskProvider.Verify(d => d.CreateFolder(targetMediaBox2dDir), Times.Once);
            _diskProvider.Verify(d => d.CopyFile(sourceBox2dFile, targetBox2dFile, true), Times.Once);
            _diskProvider.Verify(d => d.CopyFile(sourceGamelistPath, targetGamelistPath, true), Times.Once);
        }

        [TestCase(SdCardDeviceProfile.MiSTer, "snes", "SNES", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "ps1", "PlayStation", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "n64", "Nintendo 64", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "3ds", "Nintendo 3DS", false)]
        [TestCase(SdCardDeviceProfile.MiSTer, "ps2", "PlayStation 2", false)]
        [TestCase(SdCardDeviceProfile.MiSTer, "gamecube", "GameCube", false)]
        [TestCase(SdCardDeviceProfile.OnionOS, "ps1", "PlayStation", true)]
        [TestCase(SdCardDeviceProfile.OnionOS, "3ds", "Nintendo 3DS", false)]
        [TestCase(SdCardDeviceProfile.GarlicOS, "gba", "Game Boy Advance", true)]
        [TestCase(SdCardDeviceProfile.GarlicOS, "3ds", "Nintendo 3DS", false)]
        public void should_filter_supported_platforms_for_hardware_profile(SdCardDeviceProfile profile, string slug, string title, bool expected)
        {
            _subject.IsPlatformSupportedByProfile(profile, slug, title).Should().Be(expected);
        }

        [Test]
        public void should_ignore_bios_files_during_sd_export()
        {
            var sourceRomPath = Path.Combine("C:", "Library", "Neo Geo", "Metal Slug.zip");
            var sourceBiosPath = Path.Combine("C:", "Library", "Neo Geo", "BIOS", "sp1-u4.bin");
            var sourceBiosFlaggedPath = Path.Combine("C:", "Library", "PlayStation", "[BIOS] PlayStation (USA).bin");
            var mountPath = Path.Combine("E:", "ExportSD");

            _diskProvider.Setup(d => d.FileExists(sourceRomPath)).Returns(true);
            _diskProvider.Setup(d => d.FileExists(sourceBiosPath)).Returns(true);
            _diskProvider.Setup(d => d.FileExists(sourceBiosFlaggedPath)).Returns(true);

            var result = _subject.ExportToSdCard(
                SdCardDeviceProfile.MiSTer,
                mountPath,
                new List<SdCardExportItem>
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = sourceRomPath,
                        PlatformFolder = "Neo Geo",
                        GameTitle = "Metal Slug"
                    },
                    new SdCardExportItem
                    {
                        SourceFilePath = sourceBiosPath,
                        PlatformFolder = "Neo Geo",
                        GameTitle = "sp1-u4"
                    },
                    new SdCardExportItem
                    {
                        SourceFilePath = sourceBiosFlaggedPath,
                        PlatformFolder = "PlayStation",
                        GameTitle = "[BIOS] PlayStation"
                    }
                },
                overwrite: true);

            result.ExportedCount.Should().Be(1);
            _diskProvider.Verify(d => d.CopyFile(sourceRomPath, It.IsAny<string>(), true), Times.Once);
            _diskProvider.Verify(d => d.CopyFile(sourceBiosPath, It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
            _diskProvider.Verify(d => d.CopyFile(sourceBiosFlaggedPath, It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public void should_sort_exported_roms_into_region_folders_within_platform()
        {
            var onionUsa = _subject.BuildDeviceRelativePath(
                SdCardDeviceProfile.OnionOS,
                "SNES",
                "Super Mario World",
                "Super Mario World (USA).sfc",
                "US");
            onionUsa.Should().Be(Path.Combine("Roms", "SFC", "US", "Super Mario World (USA).sfc"));

            var misterEur = _subject.BuildDeviceRelativePath(
                SdCardDeviceProfile.MiSTer,
                "Genesis",
                "Streets of Rage 2",
                "Streets of Rage 2 (Europe).md");
            misterEur.Should().Be(Path.Combine("games", "Genesis", "EUR", "N-S", "Streets of Rage 2 (Europe).md"));

            var batoceraJpn = _subject.BuildDeviceRelativePath(
                SdCardDeviceProfile.Batocera,
                "SNES",
                "Mother 2",
                "Mother 2 (Japan).sfc",
                "JPN");
            batoceraJpn.Should().Be(Path.Combine("roms", "snes", "JPN", "Mother 2 (Japan).sfc"));
        }

        [TestCase(SdCardDeviceProfile.OnionOS, "PlayStation", "scph5501.bin", "BIOS", "scph5501.bin")]
        [TestCase(SdCardDeviceProfile.MiSTer, "PlayStation", "scph5501.bin", "games", "PSX\\scph5501.bin")]
        [TestCase(SdCardDeviceProfile.AnaloguePocket, "Game Boy Advance", "gba_bios.bin", "Assets", "gba\\common\\gba_bios.bin")]
        [TestCase(SdCardDeviceProfile.RetroArch, "PlayStation", "scph5501.bin", "system", "scph5501.bin")]
        [TestCase(SdCardDeviceProfile.Batocera, "PlayStation", "scph5501.bin", "bios", "scph5501.bin")]
        public void should_build_device_bios_relative_path(
            SdCardDeviceProfile profile,
            string platformFolder,
            string biosFileName,
            string expectedRoot,
            string expectedRest)
        {
            var expected = Path.Combine(expectedRoot, expectedRest.Replace('\\', Path.DirectorySeparatorChar));
            _subject.BuildDeviceBiosRelativePath(profile, platformFolder, biosFileName).Should().Be(expected);
        }

        [Test]
        public void should_copy_and_rename_bios_when_is_bios_is_enabled_and_skip_when_disabled()
        {
            var sourceBios = "/library/PlayStation/[BIOS] PlayStation (USA).bin";
            _diskProvider.Setup(x => x.FileExists(sourceBios)).Returns(true);
            _diskProvider.Setup(x => x.FileExists(It.Is<string>(p => p != sourceBios))).Returns(false);

            var skippedResult = _subject.ExportToSdCard(
                SdCardDeviceProfile.OnionOS,
                "/sd",
                new[]
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = sourceBios,
                        PlatformFolder = "PlayStation",
                        GameTitle = "PS1 BIOS",
                        IsBios = false
                    }
                });

            skippedResult.ExportedCount.Should().Be(0);

            var copiedResult = _subject.ExportToSdCard(
                SdCardDeviceProfile.OnionOS,
                "/sd",
                new[]
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = sourceBios,
                        PlatformFolder = "PlayStation",
                        GameTitle = "PS1 BIOS",
                        IsBios = true,
                        CanonicalBiosFileName = "scph5501.bin"
                    }
                });

            copiedResult.ExportedCount.Should().Be(1);
            copiedResult.DestinationPaths.Should().ContainSingle(p => p == Path.Combine("/sd", "BIOS", "scph5501.bin"));
            _diskProvider.Verify(x => x.CopyFile(sourceBios, Path.Combine("/sd", "BIOS", "scph5501.bin"), false), Times.Once);
        }

        [TestCase(SdCardDeviceProfile.OnionOS, "ps1", "Silent Hill", "Silent Hill.chd", "Roms", "PS", "Silent Hill.chd")]
        [TestCase(SdCardDeviceProfile.OnionOS, "atari2600", "Pitfall!", "Pitfall!.a26", "Roms", "ATARI", "Pitfall!.a26")]
        [TestCase(SdCardDeviceProfile.GarlicOS, "tg16", "Bonk's Adventure", "Bonk's Adventure.pce", "Roms", "PCE", "Bonk's Adventure.pce")]
        [TestCase(SdCardDeviceProfile.AnaloguePocket, "supergrafx", "Aldynes", "Aldynes.sgx", "Assets", "pce", "Aldynes.sgx")]
        [TestCase(SdCardDeviceProfile.MiSTer, "neogeocd", "Metal Slug", "Metal Slug.chd", "games", "NeoGeoCD", "Metal Slug.chd")]
        [TestCase(SdCardDeviceProfile.Batocera, "pokemonmini", "Pokemon Party Mini", "Pokemon Party Mini.min", "roms", "pokemini", "Pokemon Party Mini.min")]
        [TestCase(SdCardDeviceProfile.ArkOS, "jaguarcd", "Battlemorph", "Battlemorph.chd", "roms", "atarijaguarcd", "Battlemorph.chd")]
        [TestCase(SdCardDeviceProfile.EmulationStation, "cd32", "Banshee", "Banshee.chd", "ROMs", "amigacd32", "Banshee.chd")]
        [TestCase(SdCardDeviceProfile.TwilightMenu, "dsiware", "Shantae", "Shantae.nds", "roms", "nds", "Shantae.nds")]
        public void should_resolve_canonical_slugs_for_sd_card_profiles(
            SdCardDeviceProfile profile,
            string slug,
            string gameTitle,
            string fileName,
            string expectedRootSegment,
            string expectedSecondSegment,
            string expectedLeaf)
        {
            var relativePath = _subject.BuildDeviceRelativePath(profile, slug, gameTitle, fileName);

            relativePath.Should().StartWith(Path.Combine(expectedRootSegment, expectedSecondSegment));
            relativePath.Should().EndWith(expectedLeaf);
        }

        [TestCase(SdCardDeviceProfile.OnionOS, "vb", "Virtual Boy", true)]
        [TestCase(SdCardDeviceProfile.GarlicOS, "vb", "Virtual Boy", true)]
        [TestCase(SdCardDeviceProfile.ArkOS, "vb", "Virtual Boy", true)]
        [TestCase(SdCardDeviceProfile.FXPakPro, "sufamiturbo", "Bandai Sufami Turbo", true)]
        [TestCase(SdCardDeviceProfile.EZFlash, "ereader", "Nintendo e-Reader", true)]
        [TestCase(SdCardDeviceProfile.TwilightMenu, "dsiware", "Nintendo DSi Shop", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "cd32", "Commodore Amiga CD32", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "channelf", "Fairchild Channel F", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "pokemonmini", "Nintendo Pokemon Mini", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "gameandwatch", "Nintendo Game & Watch", true)]
        [TestCase(SdCardDeviceProfile.MiSTer, "gx4000", "Amstrad GX4000", true)]
        [TestCase(SdCardDeviceProfile.AnaloguePocket, "tgcd", "NEC TurboGrafx-CD", true)]
        [TestCase(SdCardDeviceProfile.AnaloguePocket, "satellaview", "Nintendo Satellaview", true)]
        [TestCase(SdCardDeviceProfile.AnaloguePocket, "atari5200", "Atari 5200", true)]
        [TestCase(SdCardDeviceProfile.AnaloguePocket, "switch", "Nintendo Switch", false)]
        [TestCase(SdCardDeviceProfile.EverDrive, "wonderswan", "Bandai WonderSwan Color", true)]
        public void should_check_expanded_profile_platform_support(SdCardDeviceProfile profile, string slug, string title, bool expected)
        {
            _subject.IsPlatformSupportedByProfile(profile, slug, title).Should().Be(expected);
        }

        [TestCase("ps1", "Final Fantasy VII", "Final Fantasy VII.cue")]
        [TestCase("jaguarcd", "Battlemorph", "Battlemorph.cue")]
        [TestCase("cd32", "Banshee", "Banshee.cue")]
        [TestCase("pcfx", "Team Innocent", "Team Innocent.cue")]
        [TestCase("cdi", "Hotel Mario", "Hotel Mario.cue")]
        [TestCase("neogeocd", "Metal Slug", "Metal Slug.cue")]
        public void should_compress_canonical_disc_slugs_to_chd_on_retroarch(string slug, string title, string fileName)
        {
            var plan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.RetroArch,
                slug,
                title,
                fileName,
                optimizeFormatsForDevice: true);

            plan.Transformation.Should().Be(SdCardFormatTransformation.CompressDiscToChd);
            plan.RelativeDestinationPath.Should().EndWith(".chd");
        }

        [TestCase("atari2600", "Pitfall!", "Pitfall!.zip", ".a26")]
        [TestCase("gba", "Metroid Fusion", "Metroid Fusion.zip", ".gba")]
        [TestCase("supergrafx", "Aldynes", "Aldynes.zip", ".sgx")]
        [TestCase("vb", "Wario Land", "Wario Land.zip", ".vb")]
        public void should_extract_zip_to_canonical_raw_extension(string slug, string title, string fileName, string expectedExt)
        {
            var plan = _subject.ResolveExportPlan(
                SdCardDeviceProfile.EverDrive,
                slug,
                title,
                fileName,
                optimizeFormatsForDevice: true);

            plan.Transformation.Should().Be(SdCardFormatTransformation.ExtractZipToRawRom);
            plan.RelativeDestinationPath.Should().EndWith(expectedExt);
        }

        [Test]
        public void should_skip_existing_destination_files_when_overwrite_is_false()
        {
            var mountPath = Path.Combine("C:", "SdCard");
            var existingSourcePath = Path.Combine("C:", "Roms", "WonderSwanColor", "Digimon.zip");
            var newSourcePath = Path.Combine("C:", "Roms", "WonderSwanColor", "Final Fantasy.zip");
            var existingDestPath = Path.Combine(
                mountPath,
                _subject.BuildDeviceRelativePath(
                    SdCardDeviceProfile.MiSTer,
                    "wsc",
                    "Digimon",
                    "Digimon.zip",
                    "Other Regions"));
            var newDestPath = Path.Combine(
                mountPath,
                _subject.BuildDeviceRelativePath(
                    SdCardDeviceProfile.MiSTer,
                    "wsc",
                    "Final Fantasy",
                    "Final Fantasy.zip",
                    "Other Regions"));

            _diskProvider.Setup(d => d.FileExists(existingSourcePath)).Returns(true);
            _diskProvider.Setup(d => d.FileExists(newSourcePath)).Returns(true);
            _diskProvider.Setup(d => d.FileExists(existingDestPath)).Returns(true);
            _diskProvider.Setup(d => d.FileExists(newDestPath)).Returns(false);

            var result = _subject.ExportToSdCard(
                SdCardDeviceProfile.MiSTer,
                mountPath,
                new List<SdCardExportItem>
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = existingSourcePath,
                        PlatformFolder = "wsc",
                        RegionFolder = "Other Regions",
                        GameTitle = "Digimon"
                    },
                    new SdCardExportItem
                    {
                        SourceFilePath = newSourcePath,
                        PlatformFolder = "wsc",
                        RegionFolder = "Other Regions",
                        GameTitle = "Final Fantasy"
                    }
                },
                overwrite: false,
                useCartridgeCompression: false,
                useDiscCompression: false);

            result.ExportedCount.Should().Be(1);
            result.DestinationPaths.Should().ContainSingle().Which.Should().Be(newDestPath);
            _diskProvider.Verify(d => d.CopyFile(existingSourcePath, existingDestPath, false), Times.Never);
            _diskProvider.Verify(d => d.CopyFile(newSourcePath, newDestPath, false), Times.Once);
        }

        [Test]
        public void should_skip_duplicate_destination_paths_and_existing_zip_when_overwrite_is_false()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"controllarr_sd_dup_{System.Guid.NewGuid():N}");
            var sourceDirA = Path.Combine(tempRoot, "srcA");
            var sourceDirB = Path.Combine(tempRoot, "srcB");
            var mountPath = Path.Combine(tempRoot, "mount");
            Directory.CreateDirectory(sourceDirA);
            Directory.CreateDirectory(sourceDirB);
            Directory.CreateDirectory(mountPath);

            try
            {
                var rom1 = Path.Combine(sourceDirA, "Digimon.wsc");
                var rom2 = Path.Combine(sourceDirB, "Digimon.wsc");
                File.WriteAllBytes(rom1, new byte[] { 1, 2, 3, 4 });
                File.WriteAllBytes(rom2, new byte[] { 5, 6, 7, 8 });

                _diskProvider.Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns((string p) => File.Exists(p));
                _diskProvider.Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns((string p) => Directory.Exists(p));
                _diskProvider.Setup(d => d.CreateFolder(It.IsAny<string>()))
                    .Callback((string p) => Directory.CreateDirectory(p));

                var items = new List<SdCardExportItem>
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = rom1,
                        PlatformFolder = "wsc",
                        RegionFolder = "Other Regions",
                        GameTitle = "Digimon - Anode Tamer"
                    },
                    new SdCardExportItem
                    {
                        SourceFilePath = rom2,
                        PlatformFolder = "wsc",
                        RegionFolder = "Other Regions",
                        GameTitle = "Digimon - Anode Tamer"
                    }
                };

                var first = _subject.ExportToSdCard(
                    SdCardDeviceProfile.MiSTer,
                    mountPath,
                    items,
                    overwrite: false,
                    useCartridgeCompression: true,
                    useDiscCompression: false);

                first.ExportedCount.Should().Be(1);

                var second = _subject.ExportToSdCard(
                    SdCardDeviceProfile.MiSTer,
                    mountPath,
                    items,
                    overwrite: false,
                    useCartridgeCompression: true,
                    useDiscCompression: false);

                second.ExportedCount.Should().Be(0);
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
        public void Should_skip_junk_and_non_rom_entries_when_extracting_zip_to_raw_rom()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_ZipJunk_" + System.Guid.NewGuid().ToString("N"));
            var sourceDir = Path.Combine(tempRoot, "source");
            var mountPath = Path.Combine(tempRoot, "sdcard");
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(mountPath);

            try
            {
                var zipPath = Path.Combine(sourceDir, "Super Mario World (USA).zip");
                using (var archive = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
                {
                    var macJunk = archive.CreateEntry("__MACOSX/._Super Mario World (USA).sfc");
                    using (var s = macJunk.Open())
                    {
                        s.Write(new byte[] { 0x00, 0x05, 0x16, 0x07 });
                    }

                    var readme = archive.CreateEntry("readme.txt");
                    using (var s = readme.Open())
                    {
                        var bytes = System.Text.Encoding.UTF8.GetBytes("not a rom");
                        s.Write(bytes, 0, bytes.Length);
                    }

                    var rom = archive.CreateEntry("Super Mario World (USA).sfc");
                    using (var s = rom.Open())
                    {
                        var bytes = System.Text.Encoding.UTF8.GetBytes("ACTUAL_ROM_DATA");
                        s.Write(bytes, 0, bytes.Length);
                    }
                }

                _diskProvider.Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns((string p) => File.Exists(p));
                _diskProvider.Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns((string p) => Directory.Exists(p));
                _diskProvider.Setup(d => d.CreateFolder(It.IsAny<string>()))
                    .Callback((string p) => Directory.CreateDirectory(p));

                var items = new List<SdCardExportItem>
                {
                    new SdCardExportItem
                    {
                        SourceFilePath = zipPath,
                        PlatformFolder = "snes",
                        RegionFolder = "US",
                        GameTitle = "Super Mario World (USA)"
                    }
                };

                var result = _subject.ExportToSdCard(
                    SdCardDeviceProfile.AnaloguePocket,
                    mountPath,
                    items,
                    overwrite: true,
                    useCartridgeCompression: true,
                    useDiscCompression: false);

                result.ExportedCount.Should().Be(1);
                var exportedFiles = Directory.GetFiles(mountPath, "*", SearchOption.AllDirectories);
                exportedFiles.Should().HaveCount(1);
                var exportedPath = exportedFiles[0];
                Path.GetFileName(exportedPath).Should().Be("Super Mario World (USA).sfc");
                System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(exportedPath)).Should().Be("ACTUAL_ROM_DATA");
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
