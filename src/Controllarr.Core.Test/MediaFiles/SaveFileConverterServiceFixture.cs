using System;
using System.Text;
using Controllarr.Core.MediaFiles.Export;
using Controllarr.Core.MediaFiles.Saves;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
{
    [TestFixture]
    public class SaveFileConverterServiceFixture : CoreTest<SaveFileConverterService>
    {
        [Test]
        public void should_strip_desmume_footer_when_converting_nds_dsv_to_sav()
        {
            var rawPayload = new byte[8192];
            new Random(42).NextBytes(rawPayload);

            var dsv = new byte[rawPayload.Length + 122];
            Buffer.BlockCopy(rawPayload, 0, dsv, 0, rawPayload.Length);
            var magic = Encoding.ASCII.GetBytes("|-DESMUME SAVE-|");
            Buffer.BlockCopy(magic, 0, dsv, dsv.Length - magic.Length, magic.Length);

            var result = Subject.ConvertForDevice(dsv, "Pokemon Platinum.dsv", "nds", SdCardDeviceProfile.R4);

            result.WasConverted.Should().BeTrue();
            result.TargetExtension.Should().Be(".sav");
            result.Data.Should().Equal(rawPayload);
        }

        [Test]
        public void should_extract_and_byteswap_n64_sram_from_retroarch_combined_srm_and_round_trip()
        {
            var combined = new byte[296960];
            Array.Fill(combined, (byte)0xFF);
            Array.Clear(combined, 0x00800, 32768 * 4);

            // Place 4-byte pattern 0x11 0x22 0x33 0x44 at SRAM offset 0x20800
            combined[0x20800] = 0x11;
            combined[0x20801] = 0x22;
            combined[0x20802] = 0x33;
            combined[0x20803] = 0x44;

            var misterResult = Subject.ConvertForDevice(combined, "Zelda OOT.srm", "n64", SdCardDeviceProfile.MiSTer);

            misterResult.WasConverted.Should().BeTrue();
            misterResult.TargetExtension.Should().Be(".sav");
            misterResult.Data.Length.Should().Be(32768);
            misterResult.Data[0].Should().Be(0x44);
            misterResult.Data[1].Should().Be(0x33);
            misterResult.Data[2].Should().Be(0x22);
            misterResult.Data[3].Should().Be(0x11);

            var retroArchRoundTrip = Subject.ConvertForDevice(misterResult.Data, "Zelda OOT.sra", "n64", SdCardDeviceProfile.RetroArch);
            retroArchRoundTrip.WasConverted.Should().BeTrue();
            retroArchRoundTrip.TargetExtension.Should().Be(".srm");
            retroArchRoundTrip.Data.Length.Should().Be(296960);
            retroArchRoundTrip.Data[0x20800].Should().Be(0x11);
            retroArchRoundTrip.Data[0x20801].Should().Be(0x22);
            retroArchRoundTrip.Data[0x20802].Should().Be(0x33);
            retroArchRoundTrip.Data[0x20803].Should().Be(0x44);
        }

        [Test]
        public void should_collapse_and_expand_genesis_16bit_saves()
        {
            var raw8Bit = new byte[] { 0x12, 0x34, 0x56, 0x78 };
            var expanded = Subject.ConvertForDevice(raw8Bit, "Sonic 3.sav", "genesis", SdCardDeviceProfile.RetroArch);

            expanded.WasConverted.Should().BeTrue();
            expanded.TargetExtension.Should().Be(".srm");
            expanded.Data.Should().Equal(new byte[] { 0xFF, 0x12, 0xFF, 0x34, 0xFF, 0x56, 0xFF, 0x78 });

            var collapsed = Subject.ConvertForDevice(expanded.Data, "Sonic 3.srm", "genesis", SdCardDeviceProfile.MiSTer);

            collapsed.WasConverted.Should().BeTrue();
            collapsed.TargetExtension.Should().Be(".sav");
            collapsed.Data.Should().Equal(raw8Bit);
        }

        [Test]
        public void should_strip_mgba_rtc_footer_for_gba_hardware_targets()
        {
            var sram = new byte[131072];
            new Random(7).NextBytes(sram);

            var withRtc = new byte[131072 + 16];
            Buffer.BlockCopy(sram, 0, withRtc, 0, sram.Length);

            var result = Subject.ConvertForDevice(withRtc, "Pokemon Emerald.srm", "gba", SdCardDeviceProfile.EZFlash);

            result.WasConverted.Should().BeTrue();
            result.TargetExtension.Should().Be(".sav");
            result.Data.Should().Equal(sram);
        }

        [Test]
        public void should_strip_ps1_dexdrive_gme_header()
        {
            var card = new byte[131072];
            new Random(99).NextBytes(card);

            var gme = new byte[3904 + 131072];
            var magic = Encoding.ASCII.GetBytes("123-456-STD");
            Buffer.BlockCopy(magic, 0, gme, 0, magic.Length);
            Buffer.BlockCopy(card, 0, gme, 3904, card.Length);

            var result = Subject.ConvertForDevice(gme, "FF7.gme", "ps1", SdCardDeviceProfile.MiSTer);

            result.WasConverted.Should().BeTrue();
            result.TargetExtension.Should().Be(".sav");
            result.Data.Should().Equal(card);
        }

        [Test]
        public void should_map_snes_save_extensions_by_device_profile()
        {
            var raw = new byte[32768];
            var mister = Subject.ConvertForDevice(raw, "Chrono Trigger.srm", "snes", SdCardDeviceProfile.MiSTer);
            mister.TargetExtension.Should().Be(".sav");
            mister.WasConverted.Should().BeTrue();

            var fxpak = Subject.ConvertForDevice(raw, "Chrono Trigger.sav", "snes", SdCardDeviceProfile.FXPakPro);
            fxpak.TargetExtension.Should().Be(".srm");
            fxpak.WasConverted.Should().BeTrue();
        }
    }
}
