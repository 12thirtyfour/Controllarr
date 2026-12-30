using Controllarr.Common.Serializer;
using Controllarr.Core.Download.Clients.Deluge;
using Controllarr.Core.Download.Clients.DownloadStation;
using Controllarr.Core.Download.Clients.Nzbget;
using Controllarr.Core.Download.Clients.QBittorrent;
using Controllarr.Core.Download.Clients.RTorrent;
using Controllarr.Core.Download.Clients.Sabnzbd;
using Controllarr.Core.Download.Clients.Transmission;
using Controllarr.Core.Download.Clients.Tribler;
using Controllarr.Core.Download.Clients.UTorrent;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Download.DownloadClientTests
{
    [TestFixture]
    public class DownloadClientSettingsBackwardsCompatibilityFixture
    {
        [Test]
        public void should_deserialize_legacy_sabnzbd_settings_and_reserialize_with_rom_keys()
        {
            var json = "{\"host\":\"localhost\",\"port\":8080,\"tvCategory\":\"legacy-roms\",\"recentTvPriority\":1,\"olderTvPriority\":-1}";

            var settings = STJson.Deserialize<SabnzbdSettings>(json);

            settings.RomCategory.Should().Be("legacy-roms");
            settings.RecentRomPriority.Should().Be(1);
            settings.OlderRomPriority.Should().Be(-1);

            var reserialized = STJson.ToJson(settings);
            reserialized.Should().Contain("\"romCategory\": \"legacy-roms\"");
            reserialized.Should().NotContain("tvCategory");
            reserialized.Should().NotContain("recentTvPriority");
            reserialized.Should().NotContain("olderTvPriority");
        }

        [Test]
        public void should_deserialize_legacy_transmission_settings()
        {
            var json = "{\"host\":\"localhost\",\"port\":9091,\"tvCategory\":\"legacy-tv\",\"tvImportedCategory\":\"imported-roms\",\"tvDirectory\":\"/downloads/roms\",\"recentTvPriority\":2,\"olderTvPriority\":1}";

            var settings = STJson.Deserialize<TransmissionSettings>(json);

            settings.RomCategory.Should().Be("legacy-tv");
            settings.RomImportedCategory.Should().Be("imported-roms");
            settings.RomDirectory.Should().Be("/downloads/roms");
            settings.RecentRomPriority.Should().Be(2);
            settings.OlderRomPriority.Should().Be(1);

            var reserialized = STJson.ToJson(settings);
            reserialized.Should().Contain("\"romCategory\": \"legacy-tv\"");
            reserialized.Should().Contain("\"romDirectory\": \"/downloads/roms\"");
            reserialized.Should().NotContain("tvCategory");
            reserialized.Should().NotContain("tvDirectory");
        }

        [Test]
        public void should_deserialize_legacy_deluge_qbittorrent_rtorrent_nzbget_utorrent_downloadstation_tribler_settings()
        {
            var deluge = STJson.Deserialize<DelugeSettings>("{\"tvCategory\":\"deluge-cat\",\"tvImportedCategory\":\"deluge-imp\",\"recentTvPriority\":1,\"olderTvPriority\":2}");
            deluge.RomCategory.Should().Be("deluge-cat");
            deluge.RomImportedCategory.Should().Be("deluge-imp");
            deluge.RecentRomPriority.Should().Be(1);
            deluge.OlderRomPriority.Should().Be(2);

            var qbit = STJson.Deserialize<QBittorrentSettings>("{\"tvCategory\":\"qbit-cat\",\"tvImportedCategory\":\"qbit-imp\",\"recentTvPriority\":1,\"olderTvPriority\":2}");
            qbit.RomCategory.Should().Be("qbit-cat");
            qbit.RomImportedCategory.Should().Be("qbit-imp");
            qbit.RecentRomPriority.Should().Be(1);
            qbit.OlderRomPriority.Should().Be(2);

            var rtorrent = STJson.Deserialize<RTorrentSettings>("{\"tvCategory\":\"rt-cat\",\"tvImportedCategory\":\"rt-imp\",\"tvDirectory\":\"/rt\",\"recentTvPriority\":3,\"olderTvPriority\":1}");
            rtorrent.RomCategory.Should().Be("rt-cat");
            rtorrent.RomImportedCategory.Should().Be("rt-imp");
            rtorrent.RomDirectory.Should().Be("/rt");
            rtorrent.RecentRomPriority.Should().Be(3);
            rtorrent.OlderRomPriority.Should().Be(1);

            var nzbget = STJson.Deserialize<NzbgetSettings>("{\"tvCategory\":\"nzb-cat\",\"recentTvPriority\":50,\"olderTvPriority\":-50}");
            nzbget.RomCategory.Should().Be("nzb-cat");
            nzbget.RecentRomPriority.Should().Be(50);
            nzbget.OlderRomPriority.Should().Be(-50);

            var utorrent = STJson.Deserialize<UTorrentSettings>("{\"tvCategory\":\"ut-cat\",\"tvImportedCategory\":\"ut-imp\",\"recentTvPriority\":1,\"olderTvPriority\":0}");
            utorrent.RomCategory.Should().Be("ut-cat");
            utorrent.RomImportedCategory.Should().Be("ut-imp");
            utorrent.RecentRomPriority.Should().Be(1);
            utorrent.OlderRomPriority.Should().Be(0);

            var ds = STJson.Deserialize<DownloadStationSettings>("{\"tvCategory\":\"ds-cat\",\"tvDirectory\":\"roms/dir\"}");
            ds.RomCategory.Should().Be("ds-cat");
            ds.RomDirectory.Should().Be("roms/dir");

            var tribler = STJson.Deserialize<TriblerDownloadSettings>("{\"tvCategory\":\"tr-cat\",\"tvDirectory\":\"/tr\"}");
            tribler.RomCategory.Should().Be("tr-cat");
            tribler.RomDirectory.Should().Be("/tr");
        }
    }
}
