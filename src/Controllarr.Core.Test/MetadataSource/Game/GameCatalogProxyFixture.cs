using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Languages;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MetadataSource.Game
{
    [TestFixture]
    public class GameCatalogProxyFixture : CoreTest<GameCatalogProxy>
    {
        [Test]
        public void should_return_pokemon_games_when_searching_for_pokemon()
        {
            var results = Subject.SearchForNewSeries("Pokemon", Language.English);

            results.Should().NotBeEmpty();
            results.Should().Contain(r => r.Title.Contains("Pokemon - Emerald Version"));
            results.Should().Contain(r => r.Title.Contains("Pokemon - FireRed Version"));
            results.Should().Contain(r => r.Title.Contains("Pokemon - Red Version"));
            results.Where(r => r.TitleSlug != "pokemonmini").All(r => r.CatalogId >= 100000).Should().BeTrue();
        }

        [Test]
        public void should_return_empty_when_searching_for_tv_show()
        {
            var results = Subject.SearchForNewSeries("Breaking Bad", Language.English);

            results.Should().BeEmpty();
        }

        [Test]
        public void should_return_platform_when_searching_for_console_name_or_alias()
        {
            var results = Subject.SearchForNewSeries("SNES", Language.English);

            results.Should().NotBeEmpty();
            results.First().Title.Should().Be("Super Nintendo Entertainment System");
            results.First().TitleSlug.Should().Be("snes");
            results.First().Seasons.Should().HaveCount(10);
        }

        [Test]
        public void should_return_platform_and_regional_games_from_get_series_info()
        {
            Subject.InvalidatePlatformCache(1011);

            var emptyTuple = Subject.GetSeriesInfo(1011, Language.English, null);
            emptyTuple.Item2.Should().BeEmpty();

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile>
                {
                    new Controllarr.Core.Dat.DatFile { Id = 1101, Name = "Nintendo - Game Boy Advance (No-Intro)", Category = "No-Intro" }
                });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("gba", "Nintendo Game Boy Advance", Moq.It.IsAny<string>()))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 1101,
                        GameName = "Pokemon - Emerald Version (USA, Europe)",
                        RomName = "Pokemon - Emerald Version (USA, Europe).gba",
                        Crc32 = "1f1c08fb",
                        Region = "USA, Europe"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 1101,
                        GameName = "Metroid Fusion (USA)",
                        RomName = "Metroid Fusion (USA).gba",
                        Crc32 = "6c75479c",
                        Region = "USA"
                    }
                });

            Subject.InvalidatePlatformCache(1011);
            var tuple = Subject.GetSeriesInfo(1011, Language.English, null);

            tuple.Item1.Title.Should().Be("Nintendo Game Boy Advance");
            tuple.Item1.Seasons.Should().NotBeEmpty();
            tuple.Item1.Seasons.Should().OnlyContain(s => tuple.Item2.Any(e => e.RegionNumber == s.RegionNumber));
            tuple.Item2.Should().NotBeEmpty();
            tuple.Item2.Should().Contain(e => e.Title.Contains("Pokemon - Emerald Version") && e.RegionNumber == GameCatalogProxy.RegionUsa);
        }

        [Test]
        public void should_resolve_parent_platform_when_get_series_info_called_with_game_id()
        {
            var emeraldDatEntry = new Controllarr.Core.Dat.DatEntry
            {
                DatFileId = 1101,
                GameName = "Pokemon - Emerald Version (USA, Europe)",
                RomName = "Pokemon - Emerald Version (USA, Europe).gba",
                Crc32 = "1f1c08fb",
                Region = "USA, Europe"
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile>
                {
                    new Controllarr.Core.Dat.DatFile { Id = 1101, Name = "Nintendo - Game Boy Advance (No-Intro)", Category = "No-Intro" }
                });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.SearchByName("Pokemon Emerald", Moq.It.IsAny<int>()))
                .Returns(new List<Controllarr.Core.Dat.DatEntry> { emeraldDatEntry });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("gba", "Nintendo Game Boy Advance", Moq.It.IsAny<string>()))
                .Returns(new List<Controllarr.Core.Dat.DatEntry> { emeraldDatEntry });

            Subject.InvalidatePlatformCache(1011);
            var searchResults = Subject.SearchForNewSeries("Pokemon Emerald", Language.English);
            var emerald = searchResults.First(r => r.Title.Contains("Pokemon - Emerald Version"));

            var tuple = Subject.GetSeriesInfo(emerald.CatalogId, Language.English, null);

            tuple.Item1.Title.Should().Be("Nintendo Game Boy Advance");
            Subject.HasPendingGameSelections(tuple.Item1.CatalogId).Should().BeTrue();
            tuple.Item2.Where(e => e.Monitored).Should().ContainSingle(e => e.Title.Contains("Pokemon - Emerald Version"));

            Subject.ClearPendingPlatformSelections(tuple.Item1.CatalogId);
        }

        [Test]
        public void should_populate_full_nes_catalog_and_separate_unlicensed_and_prerelease_versions()
        {
            var sampleDat = @"
game (
	name ""Super Mario Bros. (USA)""
	rom ( name ""Super Mario Bros. (USA).nes"" size 40976 crc 3337ec47 )
)
game (
	name ""Super Mario Bros. (USA) (Rev 1)""
	rom ( name ""Super Mario Bros. (USA) (Rev 1).nes"" size 40976 crc d445f698 )
)
game (
	name ""Super Mario Bros. (USA) (Beta)""
	rom ( name ""Super Mario Bros. (USA) (Beta).nes"" size 40976 crc a1b2c3d4 )
)
game (
	name ""Bible Adventures (USA)""
	rom ( name ""Bible Adventures (USA) (Unl).nes"" size 131088 crc b2c3d4e5 )
)
game (
	name ""Micro Mages (World)""
	rom ( name ""Micro Mages (World) (Aftermarket) (Unl).nes"" size 40976 crc c3d4e5f6 )
)
game (
	name ""Hashless Prototype Game (USA)""
	rom ( name ""Hashless Prototype Game (USA).nes"" size 40976 )
)";

            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .Setup(c => c.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("no-intro"))))
                .Returns((Controllarr.Common.Http.HttpRequest r) => new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), sampleDat));

            var tuple = Subject.GetSeriesInfo(1001, Language.English, null);

            tuple.Item1.Title.Should().Be("Nintendo Entertainment System");
            tuple.Item1.Images.Should().Contain(i => i.RemoteUrl == "/Content/Images/Consoles/nes.png");

            var usaEpisodes = tuple.Item2.Where(e => e.RegionNumber == GameCatalogProxy.RegionUsa).ToList();
            usaEpisodes.Should().Contain(e => e.Title == "Super Mario Bros.");
            usaEpisodes.Should().Contain(e => e.Title == "Super Mario Bros." && e.FinaleType == "Rev 1");
            usaEpisodes.Should().Contain(e => e.Title == "Super Mario Bros." && e.FinaleType == "Beta");

            var unlicensedEpisodes = tuple.Item2.Where(e => e.RegionNumber == GameCatalogProxy.RegionUnlicensed).ToList();
            unlicensedEpisodes.Should().Contain(e => e.Title.Contains("Bible Adventures"));

            var aftermarketEpisodes = tuple.Item2.Where(e => e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew).ToList();
            aftermarketEpisodes.Should().Contain(e => e.Title.Contains("Micro Mages"));
            tuple.Item2.Should().NotContain(e => e.Title.Contains("Hashless Prototype"));

            GameCatalogProxy.IsPreReleaseVersion("Proto", "Star Fox 2 (USA) (Proto)").Should().BeTrue();
            GameCatalogProxy.IsPreReleaseVersion("Beta", "Legend of Zelda, The (USA) (Beta)").Should().BeTrue();
            GameCatalogProxy.IsPreReleaseVersion("Retail (v1.0)", "Super Mario Bros. (World)").Should().BeFalse();
        }

        [Test]
        public void should_cross_reference_separate_databases_without_populating_duplicates()
        {
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform("snes", Moq.It.IsAny<string>(), Moq.It.IsAny<string>()))
                .Returns(new System.Collections.Generic.List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 1,
                        GameName = "EarthBound (USA)",
                        RomName = "EarthBound (USA).sfc",
                        Sha1 = "1111111111111111111111111111111111111111"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 2,
                        GameName = "1 Super Nintendo/USA/EarthBound (USA).sfc",
                        RomName = "1 Super Nintendo/USA/EarthBound (USA).sfc",
                        Sha1 = "1111111111111111111111111111111111111111"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 3,
                        GameName = "Terranigma (Europe)",
                        RomName = "Terranigma (Europe).sfc",
                        Sha1 = "2222222222222222222222222222222222222222"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 4,
                        GameName = "1 Super Nintendo/Europe/Terranigma (Europe).sfc",
                        RomName = "1 Super Nintendo/Europe/Terranigma (Europe).sfc",
                        Sha256 = "3333333333333333333333333333333333333333333333333333333333333333"
                    }
                });

            Subject.InvalidatePlatformCache(1003);
            var tuple = Subject.GetSeriesInfo(1003, Language.English, null);

            tuple.Item2.Where(e => e.Title == "EarthBound" && e.RegionNumber == GameCatalogProxy.RegionUsa)
                .Should().ContainSingle();
            tuple.Item2.Where(e => e.Title == "Terranigma" && e.RegionNumber == GameCatalogProxy.RegionEurope)
                .Should().ContainSingle();
            tuple.Item2.Select(e => e.AbsoluteGameNumber).Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void should_default_to_decrypted_catalog_for_nds_and_support_encrypted_preference_and_smdb_and_nswdb()
        {
            var decryptedNdsDat = @"
game (
	name ""Chrono Trigger (USA) (Decrypted)""
	rom ( name ""Chrono Trigger (USA).nds"" size 67108864 crc 3333cccc )
)
game (
	name ""Pokemon - HeartGold Version (USA)""
	rom ( name ""Pokemon - HeartGold Version (USA).nds"" size 134217728 crc 1111aaaa )
)";
            var encryptedNdsDat = @"
game (
	name ""Pokemon - HeartGold Version (USA)""
	rom ( name ""Pokemon - HeartGold Version (USA).nds"" size 134217728 crc 2222bbbb )
)";
            var smdbContent = "aabbccddeeff00112233445566778899aabbccddeeff00112233445566778899\tNeoSD/World/Garou - Mark of the Wolves (World).neo\t1122334455667788990011223344556677889900\t11223344556677889900112233445566\tdeadbeef";
            var nswdbXml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<releases>
  <release>
    <name>Metroid Dread</name>
    <region>USA</region>
    <imgcrc>12345678</imgcrc>
    <revision>0</revision>
  </release>
  <release>
    <name>(EN)</name>
    <releasename>Lapis_x_Labyrinth_Limited_Edition_NSW-SUXXORS</releasename>
    <region>WLD</region>
    <imgcrc>87654321</imgcrc>
    <revision>0</revision>
  </release>
  <release>
    <name>(EN) (WORLD)</name>
    <region>WLD</region>
    <imgcrc>11223344</imgcrc>
    <revision>0</revision>
  </release>
</releases>";

            var httpMock = Mocker.GetMock<Controllarr.Common.Http.IHttpClient>();
            httpMock
                .Setup(c => c.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("DS%20(Decrypted).dat"))))
                .Returns((Controllarr.Common.Http.HttpRequest r) => new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), decryptedNdsDat));

            httpMock
                .Setup(c => c.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("Nintendo%20-%20Nintendo%20DS.dat"))))
                .Returns((Controllarr.Common.Http.HttpRequest r) => new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), encryptedNdsDat));

            httpMock
                .Setup(c => c.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("Darksoft%20Neo%20Geo%20SMDB.txt") || r.Url.FullUri.Contains("NeoSD%20SMDB.txt"))))
                .Returns((Controllarr.Common.Http.HttpRequest r) => new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), smdbContent));

            httpMock
                .Setup(c => c.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("nswdb.com/xml.php"))))
                .Returns((Controllarr.Common.Http.HttpRequest r) => new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), nswdbXml));

            Subject.InvalidatePlatformCache();

            // 1. Nintendo DS (1012) selects Decrypted vs Encrypted feeds per encryptionPreference
            //    and monitors NotEncrypted by default, Encrypted when "encrypted", or both when "both".
            var ndsNotEncrypted = Subject.GetSeriesInfo(1012, Language.English, "notEncrypted");
            ndsNotEncrypted.Item2.Should().Contain(e => e.Title.Contains("Chrono Trigger"));
            var heartGoldUnencrypted = ndsNotEncrypted.Item2.First(e => e.Title == "Pokemon - HeartGold Version" && e.FinaleType != "Encrypted");
            heartGoldUnencrypted.Monitored.Should().BeTrue();
            ndsNotEncrypted.Item2.Should().NotContain(e => e.Title == "Pokemon - HeartGold Version" && e.FinaleType == "Encrypted");

            var ndsEncrypted = Subject.GetSeriesInfo(1012, Language.English, "encrypted");
            ndsEncrypted.Item2.First(e => e.Title == "Pokemon - HeartGold Version" && e.FinaleType != "Encrypted").Monitored.Should().BeFalse();
            ndsEncrypted.Item2.First(e => e.Title == "Pokemon - HeartGold Version" && e.FinaleType == "Encrypted").Monitored.Should().BeTrue();

            var ndsBoth = Subject.GetSeriesInfo(1012, Language.English, "both");
            ndsBoth.Item2.First(e => e.Title == "Pokemon - HeartGold Version" && e.FinaleType != "Encrypted").Monitored.Should().BeTrue();
            ndsBoth.Item2.First(e => e.Title == "Pokemon - HeartGold Version" && e.FinaleType == "Encrypted").Monitored.Should().BeTrue();

            // 2. SNK Neo Geo (1038) syncs SmokeMonster NeoSD SMDB
            var neoGeoTuple = Subject.GetSeriesInfo(1038, Language.English, null);
            neoGeoTuple.Item2.Should().Contain(e => e.Title.Contains("Garou - Mark of the Wolves"));

            // 3. Nintendo Switch (1014) syncs NSWDB XML
            var switchTuple = Subject.GetSeriesInfo(1014, Language.English, null);
            switchTuple.Item2.Should().Contain(e => e.Title.Contains("Metroid Dread"));
            switchTuple.Item2.Should().Contain(e => e.Title.Contains("Lapis x Labyrinth Limited Edition"));
            switchTuple.Item2.Should().NotContain(e => e.Title == "(EN) (WORLD)");
            switchTuple.Item2.Should().NotContain(e => e.Title == "(EN)");

            // 4. Standalone Arcade platform is not present
            Subject.GetAllPlatforms(Language.English).Should().NotContain(p => p.TitleSlug == "arcade");
        }

        [Test]
        public void should_not_duplicate_3ds_titles_when_cross_referencing_different_sources()
        {
            Subject.InvalidatePlatformCache();

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile>
                {
                    new Controllarr.Core.Dat.DatFile { Id = 1301, Name = "Nintendo - Nintendo 3DS (Decrypted) (No-Intro)", Category = "No-Intro" },
                    new Controllarr.Core.Dat.DatFile { Id = 1302, Name = "Nintendo 3DS (GameTDB)", Category = "GameTDB" }
                });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("3ds", "Nintendo 3DS", Moq.It.IsAny<string>()))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 1301,
                        GameName = "Pokemon Moon (USA)",
                        RomName = "Pokemon Moon (USA).3ds",
                        Crc32 = "a1b2c3d4",
                        Region = "USA"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 1302,
                        GameName = "Pokémon™ Moon (USA)",
                        RomName = "Pokémon™ Moon (USA).3ds",
                        Crc32 = "a1b2c3d4",
                        Region = "USA"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 1301,
                        GameName = "Pokemon Omega Ruby (USA)",
                        RomName = "Pokemon Omega Ruby (USA).3ds",
                        Crc32 = "b2c3d4e5",
                        Region = "USA"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 1302,
                        GameName = "Pokémon Omega Ruby (USA)",
                        RomName = "Pokémon Omega Ruby (USA).3ds",
                        Crc32 = "b2c3d4e5",
                        Region = "USA"
                    }
                });

            var tuple = Subject.GetSeriesInfo(1013, Language.English, "notEncrypted");
            tuple.Item1.Title.Should().Be("Nintendo 3DS");

            var moonGames = tuple.Item2.Where(e => e.Title.Contains("Moon", System.StringComparison.OrdinalIgnoreCase)).ToList();
            var unencryptedMoon = moonGames.Where(e => e.FinaleType != "Encrypted").ToList();
            unencryptedMoon.Should().ContainSingle(e => e.Title == "Pokemon Moon");

            var rubyGames = tuple.Item2.Where(e => e.Title.Contains("Omega Ruby", System.StringComparison.OrdinalIgnoreCase)).ToList();
            var unencryptedRuby = rubyGames.Where(e => e.FinaleType != "Encrypted").ToList();
            unencryptedRuby.Should().ContainSingle(e => e.Title == "Pokemon Omega Ruby");

            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokémon Moon").Should().Be("pokemonmoon");
            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokemon - Moon").Should().Be("pokemonmoon");
            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokémon™ Moon").Should().Be("pokemonmoon");
            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokemon Moon").Should().Be("pokemonmoon");

            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokémon Omega Ruby").Should().Be("pokemonomegaruby");
            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokemon - Omega Ruby").Should().Be("pokemonomegaruby");
            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokémon™ Omega Ruby").Should().Be("pokemonomegaruby");
            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Pokemon Omega Ruby").Should().Be("pokemonomegaruby");
        }

        [Test]
        public void should_parse_gametdb_xml_and_populate_games_and_dat_entries()
        {
            Subject.TryGetPlatformEntry(1014, out var switchPlatform).Should().BeTrue();

            var sampleXml = @"<xml>
  <game name=""Super Mario Odyssey (USA)"">
    <id>AAACA</id>
    <type>Switch</type>
    <region>USA</region>
    <locale lang=""EN"">
      <title>Super Mario Odyssey</title>
      <synopsis>Explore incredible places far from the Mushroom Kingdom.</synopsis>
    </locale>
    <date year=""2017"" month=""10"" day=""27""/>
    <rom version=""1.0.0"" crc=""340DE7BC"" md5=""0123456789abcdef0123456789abcdef"" sha1=""0123456789abcdef0123456789abcdef01234567"" size=""5668962304"" name=""Super Mario Odyssey (USA).xci"" />
  </game>
</xml>";

            var results = Subject.ParseGameTdbXmlContent(switchPlatform, sampleXml, new HashSet<string>());

            results.Should().NotBeEmpty();
            var game = results.First();
            game.Title.Should().Be("Super Mario Odyssey");
            game.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            game.ReleaseYear.Should().Be(2017);
            game.Overview.Should().Contain("Mushroom Kingdom");
            game.ExpectedCrc32.Should().Be("340DE7BC");
            game.ExpectedMd5.Should().Be("0123456789abcdef0123456789abcdef");
            game.ExpectedSha1.Should().Be("0123456789abcdef0123456789abcdef01234567");

            GameCatalogProxy.GetGameTdbUrl("switch").Should().Be("https://www.gametdb.com/switchtdb.zip");
            GameCatalogProxy.GetGameTdbUrl("switcheshop").Should().Be("https://www.gametdb.com/switchtdb.zip");
            GameCatalogProxy.GetGameTdbUrl("wiiu").Should().Be("https://www.gametdb.com/wiiutdb.zip");
            GameCatalogProxy.GetGameTdbUrl("wiiueshop").Should().Be("https://www.gametdb.com/wiiutdb.zip");
            GameCatalogProxy.GetGameTdbUrl("wii").Should().Be("https://www.gametdb.com/wiitdb.zip");
            GameCatalogProxy.GetGameTdbUrl("gamecube").Should().Be("https://www.gametdb.com/wiitdb.zip");
            GameCatalogProxy.GetGameTdbUrl("wiiware").Should().Be("https://www.gametdb.com/wiitdb.zip");
            GameCatalogProxy.GetGameTdbUrl("3ds").Should().Be("https://www.gametdb.com/3dstdb.zip");
            GameCatalogProxy.GetGameTdbUrl("3dseshop").Should().Be("https://www.gametdb.com/3dstdb.zip");
            GameCatalogProxy.GetGameTdbUrl("nds").Should().Be("https://www.gametdb.com/dstdb.zip");
            GameCatalogProxy.GetGameTdbUrl("dsiware").Should().Be("https://www.gametdb.com/dstdb.zip");
            GameCatalogProxy.GetGameTdbUrl("ps3").Should().Be("https://www.gametdb.com/ps3tdb.zip");
            GameCatalogProxy.GetGameTdbUrl("nes").Should().BeNull();
        }

        [Test]
        public void should_classify_gametdb_switch_regions_correctly_when_names_contain_language_tags()
        {
            Subject.TryGetPlatformEntry(1014, out var switchPlatform).Should().BeTrue();

            var sampleXml = @"<xml>
  <game name=""Monster Fruit Academy (EN,FR,JA,KO,ZHCN)"">
    <id>AABBA</id>
    <region>ALL</region>
    <languages>EN,FR,JA,KO,ZHCN</languages>
    <locale lang=""EN"">
      <title>Monster Fruit Academy</title>
    </locale>
    <rom crc=""10000001"" name=""Monster Fruit Academy.xci"" size=""1000"" />
  </game>
  <game name=""MODEL Debut 2 #nicola (JA)"">
    <id>AABBB</id>
    <region>JPN</region>
    <languages>JA</languages>
    <locale lang=""JA"">
      <title>MODEL Debut 2 #nicola</title>
    </locale>
    <rom crc=""10000002"" name=""MODEL Debut 2.xci"" size=""1000"" />
  </game>
  <game name=""PJ MASKS: HEROES OF THE NIGHT (EN,FR,DE,ES,IT,NL,PT,SE,DK,NO,FI,AR,ZHCN,RU,PL)"">
    <id>A22EA</id>
    <region>EUR</region>
    <locale lang=""EN"">
      <title>PJ MASKS: HEROES OF THE NIGHT</title>
    </locale>
    <rom crc=""10000003"" name=""PJ Masks EUR.xci"" size=""1000"" />
  </game>
  <game name=""PJ MASKS: HEROES OF THE NIGHT (EN,FR,DE,ES,IT,NL,PT,SE,DK,NO,FI,AR,ZHCN,RU,PL)"">
    <id>A22EB</id>
    <region>USA</region>
    <locale lang=""EN"">
      <title>PJ MASKS: HEROES OF THE NIGHT</title>
    </locale>
    <rom crc=""10000004"" name=""PJ Masks USA.xci"" size=""1000"" />
  </game>
  <game name=""Romancing SaGa Remastered (JA,KO,ZHCN,ZHTW)"">
    <id>AABBC</id>
    <region>KOR,TWN,CHN</region>
    <languages>JA,KO,ZHCN,ZHTW</languages>
    <locale lang=""EN"">
      <title>Romancing SaGa Remastered</title>
    </locale>
    <rom crc=""10000005"" name=""Romancing SaGa.xci"" size=""1000"" />
  </game>
</xml>";

            var results = Subject.ParseGameTdbXmlContent(switchPlatform, sampleXml, new HashSet<string>());

            results.Should().NotBeEmpty();

            var monsterFruit = results.First(g => g.NoIntroName.Contains("Monster Fruit Academy"));
            monsterFruit.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            monsterFruit.Title.Should().Be("Monster Fruit Academy");

            var modelDebut = results.First(g => g.NoIntroName.Contains("MODEL Debut 2 #nicola"));
            modelDebut.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);
            modelDebut.Title.Should().Be("MODEL Debut 2 #nicola");

            var pjMasksEur = results.First(g => g.NoIntroName.Contains("PJ MASKS") && g.RegionNumber == GameCatalogProxy.RegionEurope);
            pjMasksEur.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);

            var pjMasksUsa = results.First(g => g.NoIntroName.Contains("PJ MASKS") && g.RegionNumber == GameCatalogProxy.RegionUsa);
            pjMasksUsa.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);

            results.Where(g => g.Title == "PJ MASKS: HEROES OF THE NIGHT").Should().HaveCount(2);

            var romancingSaga = results.First(g => g.NoIntroName.Contains("Romancing SaGa Remastered"));
            romancingSaga.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);

            GameCatalogProxy.ResolveCatalogRegionLabel("ALL", "JA", null, "Some Game (JA)").Should().Be("US");
            GameCatalogProxy.ResolveCatalogRegionLabel("PAL", "EN,FR,DE", null, null).Should().Be("EUR");
            GameCatalogProxy.ResolveCatalogRegionLabel("NTSC-U", "EN", null, null).Should().Be("US");
            GameCatalogProxy.ResolveCatalogRegionLabel("World", "EN", null, null).Should().Be("US");
            GameCatalogProxy.ResolveCatalogRegionLabel("KOR,TWN,CHN", "KO,ZHCN", null, null).Should().Be("Other Regions");
        }

        [Test]
        public void should_preserve_titles_without_truncating_rev_or_numbers()
        {
            Subject.TryGetPlatformEntry(1014, out var switchPlatform);

            var revUp = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "Rev Up! RC Grand Prix (USA)", 2020, "Test");
            revUp.Should().NotBeNull();
            revUp.Title.Should().Be("Rev Up! RC Grand Prix");

            var alteredBeast = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "Altered Beast (USA)", 2018, "Test");
            alteredBeast.Should().NotBeNull();
            alteredBeast.Title.Should().Be("Altered Beast");

            var agent007 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "007: GoldenEye (USA)", 2023, "Test");
            agent007.Should().NotBeNull();
            agent007.Title.Should().Be("007: GoldenEye");

            var racing007 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "007 Racing (USA)", 2000, "Test");
            racing007.Should().NotBeNull();
            racing007.Title.Should().Be("007 Racing");
        }

        [Test]
        public void should_populate_multi_disc_game_with_disc_1_as_primary_and_all_discs_monitored()
        {
            Subject.TryGetPlatformEntry(1016, out var segaCdPlatform);
            segaCdPlatform.Should().NotBeNull();

            var disc1 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segaCdPlatform, "Night Trap (USA) (Disc 1)", 1992, "Test");
            var disc2 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segaCdPlatform, "Night Trap (USA) (Disc 2)", 1992, "Test");

            disc1.Should().NotBeNull();
            disc2.Should().NotBeNull();

            disc1.BaseTitle.Should().Be("Night Trap");
            disc2.BaseTitle.Should().Be("Night Trap");
            disc1.RevisionTag.Should().Be("Disc 1");
            disc2.RevisionTag.Should().Be("Disc 2");

            var list = new List<GameCatalogEntry> { disc1, disc2 };

            // When building the episodes for Sega CD with multi-disc game
            var cachedDatEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry { GameName = "Night Trap (USA) (Disc 1)", RomName = "Night Trap (USA) (Disc 1).chd", Crc32 = "1111aaaa", Region = "USA" },
                new Controllarr.Core.Dat.DatEntry { GameName = "Night Trap (USA) (Disc 2)", RomName = "Night Trap (USA) (Disc 2).chd", Crc32 = "2222bbbb", Region = "USA" }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform(Moq.It.IsAny<string>(), Moq.It.IsAny<string>(), Moq.It.IsAny<string>()))
                .Returns(cachedDatEntries);

            Subject.InvalidatePlatformCache(1016);
            var result = Subject.GetSeriesInfo(1016, Language.English, "notEncrypted");

            var nightTrapEpisodes = result.Item2.Where(e => e.Title == "Night Trap").ToList();
            nightTrapEpisodes.Should().HaveCount(2);

            var epDisc1 = nightTrapEpisodes.First(e => e.FinaleType == "Disc 1");
            var epDisc2 = nightTrapEpisodes.First(e => e.FinaleType == "Disc 2");

            // Both discs must be monitored on initial add
            epDisc1.Monitored.Should().BeTrue();
            epDisc2.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_identify_update_version_and_sort_order()
        {
            GameCatalogProxy.IsUpdateVersion("Update v1.2").Should().BeTrue();
            GameCatalogProxy.IsUpdateVersion("TU1").Should().BeTrue();
            GameCatalogProxy.IsUpdateVersion("Title Update 2").Should().BeTrue();
            GameCatalogProxy.IsPatchUpdateVersion("TU1").Should().BeTrue();
            GameCatalogProxy.IsPatchUpdateVersion("Title Update 2").Should().BeTrue();
            GameCatalogProxy.IsPatchUpdateVersion("DLC").Should().BeFalse();
            GameCatalogProxy.IsUpdateVersion("Retail (v1.0)").Should().BeFalse();
            GameCatalogProxy.GetRevisionSortOrder("Update v1.1").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("Update v1.2"));
            GameCatalogProxy.GetRevisionSortOrder("Update v1.2.0").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("Update v1.2.1"));
            GameCatalogProxy.GetRevisionSortOrder("TU2").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("TU10"));
            GameCatalogProxy.GetRevisionSortOrder("Title Update 2").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("Title Update 10"));
        }

        [Test]
        public void should_pair_update_with_base_game_and_bundle_with_base_title()
        {
            Subject.TryGetPlatformEntry(1040, out var n3dsPlatform);
            if (n3dsPlatform == null)
            {
                Subject.TryGetPlatformEntry(1011, out n3dsPlatform);
            }

            n3dsPlatform.Should().NotBeNull();

            var baseEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(n3dsPlatform, "Pokemon Moon (USA)", 2016, "Test");
            var updateEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(n3dsPlatform, "Pokemon Moon (USA) (Update v1.2)", 2017, "Test");

            baseEntry.Should().NotBeNull();
            updateEntry.Should().NotBeNull();

            baseEntry.BaseTitle.Should().Be("Pokemon Moon");
            updateEntry.BaseTitle.Should().Be("Pokemon Moon");
            baseEntry.RevisionTag.Should().Be("Retail (v1.0)");
            updateEntry.RevisionTag.Should().Be("Update v1.2");
        }

        [Test]
        public void should_reject_invalid_game_titles_composed_only_of_language_and_region_tags()
        {
            GameCatalogProxy.IsValidGameTitle("(EN) (WORLD)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("(EN)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("(WORLD)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("(USA)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("[EUR]").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Super Mario Odyssey (World)").Should().BeTrue();
        }

        [Test]
        public void should_deduplicate_identical_hashes_with_scrambled_names_while_preserving_distinct_hashes()
        {
            GameCatalogProxy.HasMatchingHash(
                null,
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                null,
                "12345678",
                new GameCatalogEntry
                {
                    ExpectedSha1 = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
                    ExpectedCrc32 = "12345678"
                }).Should().BeTrue();

            // Even if CRC32 collides, conflicting stronger hashes (SHA1) must NOT match
            GameCatalogProxy.HasMatchingHash(
                null,
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                null,
                "12345678",
                new GameCatalogEntry
                {
                    ExpectedSha1 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                    ExpectedCrc32 = "12345678"
                }).Should().BeFalse();
        }

        [Test]
        public void should_reject_audio_files_soundtracks_and_secondary_tracks()
        {
            GameCatalogProxy.IsValidGameTitle("03,04)MJ'sMoonwalker-SmoothCriminal").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("03TurtleVillage2").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("04FiendsPath").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("01Wilderness").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("05DeathAdder").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("05)SmoothCriminal-Solo(loop)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("02TurtleVillage1.wav").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Track 01").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Track 02").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Audio Track 2").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Data Track 1").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Sonic CD (USA) (Track 02)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Sonic CD (USA) (Track 2)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Sonic CD (USA) (Track 10)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Sonic CD (USA) [Track 03]").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("MD+ Moonwalker (Thriller).cue").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Golden Axe (loop)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Battle (noloopneeded)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Lords of Thunder (USA) (Track 08).wav").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("HideTheBaby_JAP 2.mp3").Should().BeFalse();
        }

        [Test]
        public void should_accept_valid_game_titles_with_numbers_and_hyphens()
        {
            GameCatalogProxy.IsValidGameTitle("007 - GoldenEye (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("007: The World Is Not Enough (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("10-Yard Fight (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("1942 (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("240p Test Suite (World)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("24K 4-in-1 (Asia)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("16t (Japan)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("3-D Tetris (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("7th Saga, The (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Sonic CD (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Final Fantasy VII (USA) (Disc 1)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Final Fantasy VII (USA) (Disc 2)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Resident Evil 2 (USA) (Disc 1) (Leon)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Resident Evil 2 (USA) (Disc 2) (Claire)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("R4 - Ridge Racer Type 4 (USA)").Should().BeTrue();
        }

        [Test]
        public void should_strip_track_one_from_game_and_rom_titles()
        {
            GameCatalogProxy.StripTrackOne("Sonic CD (USA) (Track 01)").Should().Be("Sonic CD (USA)");
            GameCatalogProxy.StripTrackOne("Sonic CD (USA) (Track 1)").Should().Be("Sonic CD (USA)");
            GameCatalogProxy.StripTrackOne("Sonic CD (USA) [Track 01]").Should().Be("Sonic CD (USA)");
            GameCatalogProxy.StripTrackOne("3x3 Eyes - Sanjiyan Henjou (Japan) (Rev 1) (Track 1)").Should().Be("3x3 Eyes - Sanjiyan Henjou (Japan) (Rev 1)");
        }

        [Test]
        public void should_clean_scene_release_titles_for_switch()
        {
            GameCatalogProxy.CleanSceneReleaseTitle("Taiko_no_Tatsujin_Gesshoku_no_Kishi_JAP_NSW-Caravan.xci")
                .Should().Be("Taiko no Tatsujin Gesshoku no Kishi");
            GameCatalogProxy.CleanSceneReleaseTitle("Lapis_x_Labyrinth_Limited_Edition_NSW-SUXXORS")
                .Should().Be("Lapis x Labyrinth Limited Edition");
        }

        [Test]
        public void should_classify_gameboy_rom_hacks_and_enhancements_into_rom_hacks_season()
        {
            Subject.TryGetPlatformEntry(1009, out var gbPlatform);
            gbPlatform.Should().NotBeNull();

            var hack1 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Super Mario Land (World) (DX)", 1989, "SmokeMonster HTGDB / SMDB");
            var hack2 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Metroid II - Return of Samus (USA) (Color)", 1991, "SmokeMonster HTGDB / SMDB");
            var hack3 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Pokemon Red (USA) (Colorized)", 1996, "SmokeMonster HTGDB / SMDB");
            var hack4 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "The Legend of Zelda - Link's Awakening (USA) (Enhancement)", 1993, "SmokeMonster HTGDB / SMDB");
            var hack5 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Mega Man - Dr. Wily's Revenge (USA) (Patch)", 1991, "SmokeMonster HTGDB / SMDB");
            var hack6 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Castlevania - The Adventure (USA) (Fix)", 1989, "SmokeMonster HTGDB / SMDB");
            var hack7 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Donkey Kong Land (USA) (SGB Enhanced)", 1995, "SmokeMonster HTGDB / SMDB");

            hack1.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            hack2.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            hack3.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            hack4.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            hack5.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            hack6.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            hack7.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            hack7.RevisionTag.Should().Be("SGB Enhanced");

            var official1 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Super Mario Land (World)", 1989, "No-Intro");
            var official2 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Metroid II - Return of Samus (USA)", 1991, "No-Intro");

            official1.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            official2.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
        }

        [Test]
        public void should_classify_tagged_and_database_sourced_hacks_into_rom_hacks_region()
        {
            Subject.TryGetPlatformEntry(1009, out var gbPlatform);
            gbPlatform.Should().NotBeNull();

            var taggedHack = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Pokemon - Brown Version (USA) (Hack)", 2014, "SmokeMonster HTGDB / SMDB");
            var bracketHack = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Pokemon Brown 2014 [Hack by Koolboyman]", 2014, "ROM Hacks");
            var smdbPathHack = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "1943 - The Battle of Midway (USA)", 1988, "ROM Hacks | EverDrive N8/4 Hacks/Hacks A-B/1943.nes");
            var goodToolsHack = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Super Mario World (USA)[h1]", 1991, "GoodSNES");

            taggedHack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            bracketHack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            smdbPathHack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            goodToolsHack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);

            // Retail DAT releases must remain in their retail region
            var officialRed = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Pokemon - Red Version (USA, Europe)", 1998, "No-Intro");
            var officialEmerald = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Pokemon - Emerald Version (USA, Europe)", 2005, "No-Intro");

            officialRed.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            officialEmerald.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);

            // ParsedRomInfo should also classify explicit hack tags and retail files accurately
            var parsedHack = Parser.RomParser.ParseRomName("Pokemon - Brown Version (USA) (Hack).gb");
            parsedHack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);

            var parsedOfficial = Parser.RomParser.ParseRomName("Pokemon - Red Version (USA, Europe).gb");
            parsedOfficial.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
        }

        [Test]
        public void should_isolate_bios_files_and_reject_from_regular_game_library()
        {
            Subject.TryGetPlatformEntry(1013, out var segaCdPlatform);
            segaCdPlatform.Should().NotBeNull();

            // IsValidGameTitle must reject BIOS titles
            GameCatalogProxy.IsValidGameTitle("[BIOS] Sega CD (USA) (v1.10)").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("bios_CD_U.bin").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("disksys.rom").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("cd_bios.rom").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Famicom Disk System (Japan) (Boot ROM)").Should().BeFalse();

            // CreateCatalogEntryFromNoIntroName must return null for BIOS dumps
            var biosEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segaCdPlatform, "[BIOS] Sega CD (USA) (v1.10)", 1992, "No-Intro");
            biosEntry.Should().BeNull();

            // Canonical region folder resolution must map BIOS files to "BIOS"
            GameCatalogProxy.ResolveCanonicalRegionFolderForRom("BIOS/bios_CD_U.bin", "bios_CD_U.bin").Should().Be("BIOS");
            GameCatalogProxy.ResolveCanonicalRegionFolderForRom("EverDrive/BIOS/Mega-CD 1 EU.bin", "Mega-CD 1 EU.bin").Should().Be("BIOS");

            // RegionHelper.IsBios checks
            Controllarr.Core.Games.RegionHelper.IsBios("[BIOS] Sega CD (USA)").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("bios_CD_U.bin").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("disksys.rom").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("cd_bios.rom").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("boot.ipl").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("Sonic CD (USA)").Should().BeFalse();
        }

        [Test]
        public void should_classify_tg16_and_short_region_codes_into_correct_regions()
        {
            Subject.TryGetPlatformEntry(1020, out var tg16Platform).Should().BeTrue();

            var jpShort = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(tg16Platform, "15-in-1 Mega Collection - Backtracking Ten Years (J)", 1990, "SmokeMonster HTGDB / SMDB");
            jpShort.Should().NotBeNull();
            jpShort.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);

            var euShort = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(tg16Platform, "Sample Game (E)", 1990, "SmokeMonster HTGDB / SMDB");
            euShort.Should().NotBeNull();
            euShort.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);

            var worldShort = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(tg16Platform, "Sample Game (W)", 1990, "SmokeMonster HTGDB / SMDB");
            worldShort.Should().NotBeNull();
            worldShort.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);

            var usaShort = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(tg16Platform, "Sample Game (U)", 1990, "SmokeMonster HTGDB / SMDB");
            usaShort.Should().NotBeNull();
            usaShort.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);

            var pcEnginePath = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(tg16Platform, "Untagged PC Engine Game", 1990, "SmokeMonster HTGDB / SMDB | Turbo EverDrive/2 PC Engine - A-M/Untagged PC Engine Game.pce");
            pcEnginePath.Should().NotBeNull();
            pcEnginePath.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);

            var superGrafxPath = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(tg16Platform, "Untagged SuperGrafx Game", 1990, "SmokeMonster HTGDB / SMDB | Turbo EverDrive/3 SuperGrafx/Untagged SuperGrafx Game.sgx");
            superGrafxPath.Should().NotBeNull();
            superGrafxPath.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);
        }

        [Test]
        public void should_return_all_supported_platforms_with_unique_identifiers_for_bulk_add()
        {
            var platforms = Subject.GetAllPlatforms(Language.English);

            platforms.Should().HaveCount(98);
            platforms.Select(p => p.CatalogId).Should().OnlyHaveUniqueItems();
            platforms.Select(p => p.Title).Should().OnlyHaveUniqueItems();
            platforms.Select(p => p.TitleSlug).Should().OnlyHaveUniqueItems();
            platforms.Should().OnlyContain(p => p.CatalogId > 0 && !string.IsNullOrWhiteSpace(p.Title) && !string.IsNullOrWhiteSpace(p.TitleSlug));
            platforms.Should().OnlyContain(p => p.Seasons != null && p.Seasons.Count > 0);
            platforms.Select(p => p.TitleSlug).Should().Contain(new[]
            {
                "3do", "atari5200", "colecovision", "intellivision", "vectrex",
                "pcfx", "pokemonmini", "odyssey2", "channelf", "cdi"
            });
        }

        [Test]
        public void should_classify_240p_test_suite_as_test_and_utilities_and_underscore_regions_correctly()
        {
            Subject.TryGetPlatformEntry(1022, out var segaCdPlatform).Should().BeTrue();

            var megaCd240pEu = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segaCdPlatform, "240p_MegaCD_EU", 2014, "Redump");
            megaCd240pEu.Should().NotBeNull();
            megaCd240pEu.RegionNumber.Should().Be(GameCatalogProxy.RegionUtilities);

            var suite240p = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segaCdPlatform, "240p Test Suite (USA)", 2014, "Redump");
            suite240p.Should().NotBeNull();
            suite240p.RegionNumber.Should().Be(GameCatalogProxy.RegionUtilities);

            var euUnderscore = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segaCdPlatform, "Sample_Game_EU", 1993, "Redump");
            euUnderscore.Should().NotBeNull();
            euUnderscore.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);

            var jpUnderscore = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segaCdPlatform, "Sample_Game_JP", 1993, "Redump");
            jpUnderscore.Should().NotBeNull();
            jpUnderscore.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);
        }

        [Test]
        public void should_reject_raw_title_ids_and_eboot_and_normalize_abbreviations()
        {
            GameCatalogProxy.IsValidGameTitle("00000000TU_1C421UH_201QS00000000.0000000G0EN80").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("000500001f940e00").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("EBoot").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("1ST_READ.BIN").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Halo 3 (USA)").Should().BeTrue();

            GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Donkey Kong Jr")
                .Should().Be(GameCatalogProxy.NormalizeCanonicalCrossRefTitle("Donkey Kong Junior"));

            Subject.TryGetPlatformEntry(1038, out var jaguarPlatform).Should().BeTrue();
            var gdEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(jaguarPlatform, "Sample Homebrew (USA) (GD)", 2020, "SmokeMonster");
            gdEntry.Should().NotBeNull();
            gdEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionAftermarketAndHomebrew);
        }

        [Test]
        public void should_filter_wiiu_xbox360_artifacts_and_fds_virtual_console()
        {
            GameCatalogProxy.IsValidGameTitle("00050000-1010EC00").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("00000001.app").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("title.tmd").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("58410A5A").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("TU_10L621R_000000C0").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("tu00000001_00000000").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("21271645TU_12K225K_000000O000000.00000000000O6").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("213B2D4CTU_12K21US_0000004000000.0000000000081").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("4d5307e6_00000000").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("$SystemUpdate").Should().BeFalse();

            Subject.TryGetPlatformEntry(1002, out var fdsPlatform).Should().BeTrue();
            GameCatalogProxy.CreateCatalogEntryFromNoIntroName(fdsPlatform, "Super Mario Bros. (Japan) (Wii Virtual Console)", 1986, "No-Intro")
                .Should().BeNull();
            GameCatalogProxy.CreateCatalogEntryFromNoIntroName(fdsPlatform, "Metroid (Japan) (3DS Virtual Console)", 1986, "No-Intro")
                .Should().BeNull();
            var nativeFds = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(fdsPlatform, "Metroid (Japan)", 1986, "No-Intro");
            nativeFds.Should().NotBeNull();
            nativeFds.Title.Should().Be("Metroid");
        }

        [Test]
        public void should_filter_virtual_boy_smdb_non_games_and_strip_pad_suffix()
        {
            Subject.TryGetPlatformEntry(1027, out var vbPlatform).Should().BeTrue();
            var smdbContent = string.Join("\n", new[]
            {
                "348a85b1030056edb91b9411da8df01847f787e813be803efd315d3520849fc9\tVirtual Boy/1 USA - A-Z/3-D Tetris (USA)_pad.vb\t08a1ce0ea0337a3b91e890d4423b1b3501a0e20d\t7e8014d0d080b80b2eaf77da8894efa4\tb45b10b3\t2097152",
                "1111111111111111111111111111111111111111111111111111111111111111\tVirtual Boy/unpadded/1 USA - A-Z/3-D Tetris (USA).vb\t1111111111111111111111111111111111111111\t11111111111111111111111111111111\tbb71b522\t1048576",
                "2222222222222222222222222222222222222222222222222222222222222222\tVirtual Boy/4 Game Boy Emulator/Legend of Zelda - Link's Awakening.vb\t2222222222222222222222222222222222222222\t22222222222222222222222222222222\t12345678\t1048576",
                "3333333333333333333333333333333333333333333333333333333333333333\tVirtual Boy/4 Game Boy Emulator/Scripts/1942 (USA, Europe).gbc\t3333333333333333333333333333333333333333\t33333333333333333333333333333333\t23456789\t524288",
                "4444444444444444444444444444444444444444444444444444444444444444\tVirtual Boy/5 Tools & Service Test Carts/VB Sound Tester (PD) v1 Frostgiant.vb\t4444444444444444444444444444444444444444\t44444444444444444444444444444444\t25ee69f2\t1048576",
                "5555555555555555555555555555555555555555555555555555555555555555\tVirtual Boy/unpadded/4 Hacks/InsmEdit/msvbvm50.dll\t5555555555555555555555555555555555555555\t55555555555555555555555555555555\t3456789a\t1347344",
                "6666666666666666666666666666666666666666666666666666666666666666\tVirtual Boy/unpadded/4 Homebrew/Demos & Intros/Hello, World! Demo V1.1 by Amos Bieler (PD).vb\t6666666666666666666666666666666666666666\t66666666666666666666666666666666\t456789ab\t1048576"
            });

            var method = typeof(GameCatalogProxy).GetMethod(
                "ParseHtgdbContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            method.Should().NotBeNull();

            var seenNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var entries = (List<GameCatalogEntry>)method.Invoke(
                Subject,
                new object[] { vbPlatform, smdbContent, null, seenNames, false, null });

            entries.Should().HaveCount(3);
            entries.Should().Contain(e => e.Title == "3-D Tetris" && e.NoIntroName == "3-D Tetris (USA)" && e.RegionNumber == GameCatalogProxy.RegionUsa);
            entries.Should().Contain(e => e.NoIntroName.Contains("VB Sound Tester") && e.RegionNumber == GameCatalogProxy.RegionUtilities);
            entries.Should().Contain(e => e.NoIntroName.Contains("Hello, World! Demo") && e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);
        }

        [Test]
        public void should_resolve_game_release_year_via_crc_and_normalized_title_in_libretro_dat()
        {
            Subject.TryGetPlatformEntry(1027, out var vbPlatform).Should().BeTrue();
            var datContent = string.Join("\n", new[]
            {
                "game (",
                "\tname \"3-D Tetris (USA)\"",
                "\trom ( name \"3-D Tetris (USA) (Rev 1).vb\" size 1048576 crc BB71B522 )",
                ")",
                "game (",
                "\tname \"Innsmouth no Yakata (Japan)\"",
                "\trom ( name \"Innsmouth no Yakata (Japan).vb\" size 1048576 crc 83CB6A00 )",
                ")"
            });

            var releaseDateInfoType = typeof(GameCatalogProxy).GetNestedType("ReleaseDateInfo", System.Reflection.BindingFlags.NonPublic);
            releaseDateInfoType.Should().NotBeNull();
            var dictType = typeof(Dictionary<,>).MakeGenericType(typeof(string), releaseDateInfoType);
            var lookup = System.Activator.CreateInstance(dictType, System.StringComparer.OrdinalIgnoreCase);

            var info1996 = System.Activator.CreateInstance(releaseDateInfoType);
            releaseDateInfoType.GetProperty("Year").SetValue(info1996, 1996);
            releaseDateInfoType.GetProperty("ReleaseDate").SetValue(info1996, "1996");
            dictType.GetMethod("set_Item").Invoke(lookup, new[] { "3-D Tetris", info1996 });

            var info1996Crc = System.Activator.CreateInstance(releaseDateInfoType);
            releaseDateInfoType.GetProperty("Year").SetValue(info1996Crc, 1996);
            releaseDateInfoType.GetProperty("ReleaseDate").SetValue(info1996Crc, "1996");
            dictType.GetMethod("set_Item").Invoke(lookup, new[] { "crc:83CB6A00", info1996Crc });

            var parseMethod = typeof(GameCatalogProxy).GetMethod(
                "ParseLibretroDatContent",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            parseMethod.Should().NotBeNull();

            var seenNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var entries = (List<GameCatalogEntry>)parseMethod.Invoke(
                null,
                new object[] { vbPlatform, datContent, "No-Intro", lookup, seenNames, null });

            entries.Should().HaveCount(2);
            entries[0].ReleaseYear.Should().Be(1996);
            entries[0].ReleaseDateString.Should().Be("1996");
            entries[1].ReleaseYear.Should().Be(1996);
            entries[1].ReleaseDateString.Should().Be("1996");
        }

        [Test]
        public void should_deduplicate_romhacks_across_libretro_dat_and_smdb_by_hash()
        {
            Subject.TryGetPlatformEntry(1010, out var snesPlatform).Should().BeTrue();
            var datContent = string.Join("\n", new[]
            {
                "game (",
                "\tname \"Chrono Trigger - Crimson Echoes [Hack by Kajar Laboratories]\"",
                "\trom ( name \"Chrono Trigger (USA).smc\" size 6291968 crc 2EBCEB79 md5 24955542c1ea9c5bbd21a07479e64047 sha1 a43632026948df3d288f0bb03f6c83ee8e76bdd5 )",
                ")"
            });

            var smdbContent = string.Join("\n", new[]
            {
                "d9fdfc05640522d39e1bb5ff4d082a8a93b9e7817fe6632bebe03303091d7d0c\tSD2SNES/4 Hacks/Hacks - A-R/Chrono Trigger Crimson Echoes (Hack) Kajar Laboratories.sfc\ta43632026948df3d288f0bb03f6c83ee8e76bdd5\t24955542c1ea9c5bbd21a07479e64047\t2ebceb79\t6291968",
                "d9fdfc05640522d39e1bb5ff4d082a8a93b9e7817fe6632bebe03303091d7d0c\tSD2SNES/4 Hacks/Selections/Chrono Trigger Crimson Echoes (Hack) Kajar Laboratories.sfc\ta43632026948df3d288f0bb03f6c83ee8e76bdd5\t24955542c1ea9c5bbd21a07479e64047\t2ebceb79\t6291968",
                "c28ab3ff76060214724e5ce1b8daafcb1eb49c4c72fd6f1258e04dde19d0208d\tSD2SNES/4 Hacks/Hacks - S-Z/Super Metroid Hacks/SM Ancient Chozo (Hack) v1.1 Albert V.sfc\tfa7328f225cf1ffa6d1f34487fb66e63c03ad944\ta817bc339d87dbb68fb03dae8decbcd9\t0f3890f5\t3244032"
            });

            var parseDat = typeof(GameCatalogProxy).GetMethod(
                "ParseLibretroDatContent",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var parseSmdb = typeof(GameCatalogProxy).GetMethod(
                "ParseHtgdbContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            parseDat.Should().NotBeNull();
            parseSmdb.Should().NotBeNull();

            var seenNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var seenHashes = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            var datEntries = (List<GameCatalogEntry>)parseDat.Invoke(
                null,
                new object[] { snesPlatform, datContent, "ROM Hacks", null, seenNames, seenHashes });
            var smdbEntries = (List<GameCatalogEntry>)parseSmdb.Invoke(
                Subject,
                new object[] { snesPlatform, smdbContent, null, seenNames, false, seenHashes });

            datEntries.Should().HaveCount(1);
            smdbEntries.Should().HaveCount(1);
            smdbEntries[0].ExpectedSha1.Should().Be("fa7328f225cf1ffa6d1f34487fb66e63c03ad944");
        }

        [Test]
        public void should_filter_neogeo_bios_files_from_game_regions()
        {
            Controllarr.Core.Games.RegionHelper.IsBios("neogeo.zip").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("uni-bios_4_0.rom").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("sp-s2.sp1").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("asia-s3.rom").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("neocd.bin").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsBios("000-lo.lo").Should().BeTrue();

            Subject.TryGetPlatformEntryBySlug("neogeo", out var neoGeoPlatform).Should().BeTrue();
            var datContent = string.Join("\n", new[]
            {
                "game (",
                "\tname \"neogeo\"",
                "\trom ( name \"neogeo.zip\" size 1400000 crc 12345678 )",
                ")",
                "game (",
                "\tname \"uni-bios_4_0.rom\"",
                "\trom ( name \"uni-bios_4_0.rom\" size 131072 crc 23456789 )",
                ")",
                "game (",
                "\tname \"Metal Slug (World)\"",
                "\trom ( name \"mslug.neo\" size 12582912 crc 3456789A )",
                ")"
            });

            var parseDat = typeof(GameCatalogProxy).GetMethod(
                "ParseLibretroDatContent",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            parseDat.Should().NotBeNull();

            var seenNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var seenHashes = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var entries = (List<GameCatalogEntry>)parseDat.Invoke(
                null,
                new object[] { neoGeoPlatform, datContent, "FBNeo / Neo Geo AES", null, seenNames, seenHashes });

            entries.Should().HaveCount(1);
            entries[0].Title.Should().Be("Metal Slug");
        }

        [TestCase("21CDDF46tu00000004_00000000")]
        [TestCase("435907D5000B0000tu00000001_00000000")]
        [TestCase("4541082900000001Foo Fighters - The Colour and the Shape")]
        [TestCase("4541086600000001GF2-DE-452861460830263780771277")]
        [TestCase("4541091400000001Quiet_Company_-_It's_Better_to_Spend_Money_Like_There's_No_Tomorrow_Than_Spend_Tonight_Like_There's_No_Money")]
        [TestCase("4B5907DC000000024FADBY4C65EKZ20CFFOR66F360D32ISOE174DA874B")]
        [TestCase("4FC9256Ftu00000001_00000000")]
        public void should_reject_xbox360_title_updates_and_dlc_content_ids(string title)
        {
            GameCatalogProxy.IsValidGameTitle(title).Should().BeFalse();
        }

        [Test]
        public void should_fallback_to_rom_name_when_cached_dat_entry_has_prose_description_as_game_name()
        {
            Subject.TryGetPlatformEntryBySlug("wiiu", out var wiiUPlatform).Should().BeTrue();

            var datFile = new Controllarr.Core.Dat.DatFile
            {
                Id = 9001,
                Name = "Nintendo - Nintendo Wii U (Wii U Catalog)",
                Category = "Nintendo - Wii U (Libretro)"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9001,
                    GameName = ",000 years ago, Emperor Geardo of the Naga Empire sent an army of machine soldiers to invade the sky kingdom of Garuda. Thanks to the...",
                    RomName = "Rodea the Sky Soldier (Japan).wux",
                    Sha1 = "1111111111111111111111111111111111111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9001,
                    GameName = "♯FE is a crossover role-playing video game developed by Atlus and published by Nintendo for the Wii U home console. The game is based on...",
                    RomName = "Gen'ei Ibunroku FE (Japan).wux",
                    Sha1 = "2222222222222222222222222222222222222222"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9001,
                    GameName = "13 is the Magic Number for Monster High! What if a lamp was more than it seemed? What if Whisp had...won? Monster High: 13 Wishes is a...",
                    RomName = "Monster High - 13 Wishes (USA).wux",
                    Sha1 = "3333333333333333333333333333333333333333"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { datFile });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(wiiUPlatform.Slug, wiiUPlatform.Name, wiiUPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(wiiUPlatform.CatalogId, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "Rodea the Sky Soldier");
            tuple.Item2.Should().Contain(e => e.Title == "Gen'ei Ibunroku FE");
            tuple.Item2.Should().Contain(e => e.Title == "Monster High - 13 Wishes");
            tuple.Item2.Should().NotContain(e => e.Title.Contains("Emperor Geardo"));
            tuple.Item2.Should().NotContain(e => e.Title.Contains("crossover role-playing"));
            tuple.Item2.Should().NotContain(e => e.Title.Contains("Magic Number for Monster High"));
        }

        [TestCase("320D Font Test (20190705)", true)]
        [TestCase("7800 Utility Cart (20161210)", true)]
        [TestCase("Diagnostic Test Cartridge (19xx) (Atari)", true)]
        [TestCase("Atari 7800 Development Card (USA)", true)]
        [TestCase("Mario Bros (Ice Stress Test) (20210315)", true)]
        [TestCase("Sprite Engine Test 2 (20210320)", true)]
        [TestCase("Font Check (20201202)", true)]
        [TestCase("Action Replay (USA) (Unl)", true)]
        [TestCase("GameShark Pro (USA) (v3.2)", true)]
        [TestCase("Test Drive (USA)", false)]
        [TestCase("Test Drive II - The Duel (USA)", false)]
        public void should_classify_utility_and_test_carts_into_test_and_utilities_while_allowing_real_games(string title, bool expectedTestOrUtility)
        {
            GameCatalogProxy.IsValidGameTitle(title).Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsTestOrUtility(title).Should().Be(expectedTestOrUtility);

            Subject.TryGetPlatformEntryBySlug("atari7800", out var platform).Should().BeTrue();
            var entry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(platform, title, 1990, "No-Intro");
            entry.Should().NotBeNull();
            entry.RegionNumber.Should().Be(expectedTestOrUtility ? GameCatalogProxy.RegionUtilities : GameCatalogProxy.RegionUsa);
        }

        [TestCase("CD-I World - Volume 1 - Issue 1 (USA)", true)]
        [TestCase("CD-Online - Issue 01 - Internet on TV (UK)", true)]
        [TestCase("Official PlayStation Magazine Issue 12 (USA)", true)]
        [TestCase("Bertelsmann Universallexikon (Germany)", false)]
        [TestCase("Compton's Interactive Encyclopedia (USA)", false)]
        [TestCase("World Almanac (USA)", false)]
        [TestCase("Hotel Mario (USA)", false)]
        [TestCase("Link - The Faces of Evil (USA)", false)]
        [TestCase("7th Guest, The (USA) (Disc 1) (The Game)", false)]
        public void should_classify_cdi_magazines_and_books_into_dedicated_region(string title, bool expectedMagazineOrBook)
        {
            Controllarr.Core.Games.RegionHelper.IsMagazineOrBook(title).Should().Be(expectedMagazineOrBook);

            Subject.TryGetPlatformEntryBySlug("cdi", out var platform).Should().BeTrue();
            var entry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(platform, title, 1994, "Redump");
            entry.Should().NotBeNull();
            if (expectedMagazineOrBook)
            {
                entry.RegionNumber.Should().Be(GameCatalogProxy.RegionBooksMagazinesAndSamplers);
            }
            else if (title.Contains("(Germany)", System.StringComparison.OrdinalIgnoreCase))
            {
                entry.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);
            }
            else
            {
                entry.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            }
        }

        [TestCase("Brantano Interactive (Belgium)")]
        [TestCase("Alpine Adventure (Austria)")]
        [TestCase("Swiss Alpine Challenge (Switzerland)")]
        public void should_classify_belgium_austria_and_switzerland_as_europe(string title)
        {
            Subject.TryGetPlatformEntryBySlug("cdi", out var platform).Should().BeTrue();
            var entry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(platform, title, 1995, "Redump");
            entry.Should().NotBeNull();
            entry.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);
        }

        [Test]
        public void should_strip_side_tags_for_multi_side_grouping()
        {
            GameCatalogProxy.DiscTagRegex.IsMatch("Sample Title (Side 1)").Should().BeTrue();
            GameCatalogProxy.DiscTagRegex.IsMatch("Sample Title (Side 2)").Should().BeTrue();
        }

        [Test]
        public void should_keep_smdb_demos_and_route_homebrew_demos_vs_retail_demos_while_cataloging_tools_folders()
        {
            GameCatalogProxy.ShouldSkipSmdbPath("Atari 7800/4 Homebrew/Demos/3D Test Demo 1 (PAL).a78").Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPath("SD2SNES/2 Unlicensed & Homebrew/Demos & Intros/2.68 MHz Demo (PD) Abandon.sfc").Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPath("Atari 7800/5 Tools & Service Test Carts/320D Font Test (20190705).a78").Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPath("Atari 7800/1 NTSC A-Z/Food Fight (NTSC) (Atari) (1987).a78").Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPath("Atari Jaguar/2 Jaguar CD/Baldies.j64").Should().BeTrue();
            GameCatalogProxy.ShouldSkipSmdbPath("Atari Jaguar/5 Tools & Test Carts/Memory Test.j64").Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPath("SD2SNES/3 BS-X Satellaview & Sufami Turbo/Sufami Turbo/Bishoujo Senshi Sailor Moon S - Fuwa Fuwa Panic 2 + ST BIOS (ST) [h1].sfc").Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPath("SD2SNES/5 Tools & Service Test Carts/BIOS/sgb_bios.sfc").Should().BeTrue();

            Subject.TryGetPlatformEntryBySlug("snes", out var snes).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("atari7800", out var atari7800).Should().BeTrue();

            var smdbMethod = typeof(GameCatalogProxy).GetMethod(
                "ParseHtgdbContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            smdbMethod.Should().NotBeNull();

            var snesSmdb = string.Join("\n", new[]
            {
                "1111111111111111111111111111111111111111111111111111111111111111\tSD2SNES/2 Unlicensed & Homebrew/Demos & Intros/2.68 MHz Demo (PD) Abandon.sfc\t1111111111111111111111111111111111111111\t11111111111111111111111111111111\t11111111",
                "2222222222222222222222222222222222222222222222222222222222222222\tSD2SNES/2 Unlicensed & Homebrew/Demos & Intros/Alien Cat 2 (World) (Demo) (Aftermarket) (Unl).sfc\t2222222222222222222222222222222222222222\t22222222222222222222222222222222\t22222222",
                "3333333333333333333333333333333333333333333333333333333333333333\tSD2SNES/2 Unlicensed & Homebrew/Demos & Intros/Squaresoft Mode 7 Demo (USA) (Demo).sfc\t3333333333333333333333333333333333333333\t33333333333333333333333333333333\t33333333"
            });

            var snesEntries = (List<GameCatalogEntry>)smdbMethod.Invoke(
                Subject,
                new object[] { snes, snesSmdb, null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true, null });

            snesEntries.Should().ContainSingle(e => e.Title.Contains("2.68 MHz Demo") && e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);
            snesEntries.Should().ContainSingle(e => e.Title == "Alien Cat 2" && e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);
            snesEntries.Should().ContainSingle(e => e.Title == "Squaresoft Mode 7 Demo" && e.RegionNumber == GameCatalogProxy.RegionUsa);

            var a78Smdb = "4444444444444444444444444444444444444444444444444444444444444444\tAtari 7800/4 Homebrew/Demos/3D Test Demo 1 (PAL).a78\t4444444444444444444444444444444444444444\t44444444444444444444444444444444\t44444444";
            var a78Entries = (List<GameCatalogEntry>)smdbMethod.Invoke(
                Subject,
                new object[] { atari7800, a78Smdb, null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true, null });

            a78Entries.Should().ContainSingle(e => e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);
        }

        [Test]
        public void should_reclassify_jaguar_homebrew_and_atari_st_ports_out_of_retail()
        {
            Subject.TryGetPlatformEntryBySlug("jaguar", out var jaguarPlatform).Should().BeTrue();

            var noIntroDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9101,
                Name = "Atari - Jaguar (No-Intro)",
                Category = "No-Intro"
            };
            var smdbDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9102,
                Name = "Atari - Jaguar (SmokeMonster SMDB)",
                Category = "SmokeMonster HTGDB / SMDB"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9101,
                    GameName = "1943 (World)",
                    RomName = "1943 (World).j64",
                    Sha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9101,
                    GameName = "Barbarian (World) (Atari ST)",
                    RomName = "Barbarian (World) (Atari ST).j64",
                    Sha1 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9102,
                    GameName = "1943 (World)",
                    RomName = "1943 (World).j64",
                    SmdbPath = "Atari Jaguar/4 Homebrew/1943 (World).j64",
                    Sha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9102,
                    GameName = "Alien Syndrome (World)",
                    RomName = "Alien Syndrome (World).j64",
                    SmdbPath = "Atari Jaguar/3 Atari ST Ports/Alien Syndrome (World).j64",
                    Sha1 = "cccccccccccccccccccccccccccccccccccccccc"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { noIntroDat, smdbDat });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(jaguarPlatform.Slug, jaguarPlatform.Name, jaguarPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(jaguarPlatform.CatalogId, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "1943" && e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);
            tuple.Item2.Should().NotContain(e => e.Title == "1943" && e.RegionNumber == GameCatalogProxy.RegionOtherRegions);
            tuple.Item2.Should().Contain(e => e.Title == "Barbarian" && e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);
            tuple.Item2.Should().Contain(e => e.Title == "Alien Syndrome" && e.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);
        }

        [Test]
        public void should_not_overwrite_vita_game_title_with_opaque_pkg_filename()
        {
            Subject.TryGetPlatformEntryBySlug("psvita", out var vitaPlatform).Should().BeTrue();

            var datContent = string.Join("\n", new[]
            {
                "game (",
                "\tname \"1001 Spikes (USA)\"",
                "\trom ( name \"oneMraZVABcmthdgwvoKVMXIqpXgyCrnKrRdTPfkpIZzAqJdfUONQAOsasQqRtua.pkg\" size 122689456 crc F0AD5A2D )",
                ")"
            });

            var parseDat = typeof(GameCatalogProxy).GetMethod(
                "ParseLibretroDatContent",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            parseDat.Should().NotBeNull();

            var seenNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var seenHashes = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var entries = (List<GameCatalogEntry>)parseDat.Invoke(
                null,
                new object[] { vitaPlatform, datContent, "No-Intro", null, seenNames, seenHashes });

            entries.Should().ContainSingle();
            entries[0].Title.Should().Be("1001 Spikes");
            GameCatalogProxy.IsValidGameTitle("aAcNzoilEdpKajXJobEQWFfxbTmlGdxiQqQoptBjpxJEByDfWIOXfqeBERDNMMtvotJsMPOLazeSdTgqTyTaxELgKwhvxbstygkjl").Should().BeFalse();
        }

        [Test]
        public void should_pair_psvita_and_cross_platform_dlc_entries_with_base_games()
        {
            Subject.TryGetPlatformEntryBySlug("psvita", out var vitaPlatform).Should().BeTrue();

            var datFile = new Controllarr.Core.Dat.DatFile
            {
                Id = 9002,
                Name = "Sony - PlayStation Vita (No-Intro)",
                Category = "No-Intro"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9002,
                    GameName = "AeternoBlade (USA)",
                    RomName = "AeternoBlade (USA).vpk",
                    Sha1 = "1111111111111111111111111111111111111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9002,
                    GameName = "AeternoBlade - Agent Costume (USA) (DLC)",
                    RomName = "AeternoBlade - Agent Costume (USA) (DLC).vpk",
                    Sha1 = "2222222222222222222222222222222222222222"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9002,
                    GameName = "Accel World vs. Sword Art Online - Millennium Twilight (Japan)",
                    RomName = "Accel World vs. Sword Art Online - Millennium Twilight (Japan).vpk",
                    Sha1 = "3333333333333333333333333333333333333333"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9002,
                    GameName = "Accel World vs. Sword Art Online - Millennium Twilight - Gunfire Equipment Gun Gale Online (Japan) (DLC)",
                    RomName = "Accel World vs. Sword Art Online - Millennium Twilight - Gunfire Equipment Gun Gale Online (Japan) (DLC).vpk",
                    Sha1 = "4444444444444444444444444444444444444444"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9002,
                    GameName = "Gravity Rush (USA)",
                    RomName = "Gravity Rush (USA).vpk",
                    Sha1 = "6666666666666666666666666666666666666666"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9002,
                    GameName = "Gravity Rush - Spy Pack (USA) (Add-on)",
                    RomName = "Gravity Rush - Spy Pack (USA) (Add-on).vpk",
                    Sha1 = "5555555555555555555555555555555555555555"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { datFile });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(vitaPlatform.Slug, vitaPlatform.Name, vitaPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(vitaPlatform.CatalogId, Language.English, null);

            var agentCostume = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("AeternoBlade - Agent Costume (USA) (DLC)"));
            agentCostume.Should().NotBeNull();
            agentCostume.Title.Should().Be("AeternoBlade");
            agentCostume.FinaleType.Should().Be("DLC • Agent Costume");

            var saoDlc = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Accel World vs. Sword Art Online - Millennium Twilight - Gunfire Equipment Gun Gale Online (Japan) (DLC)"));
            saoDlc.Should().NotBeNull();
            saoDlc.Title.Should().Be("Accel World vs. Sword Art Online - Millennium Twilight");
            saoDlc.FinaleType.Should().Be("DLC • Gunfire Equipment Gun Gale Online");

            var gravityDlc = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Gravity Rush - Spy Pack (USA) (Add-on)"));
            gravityDlc.Should().NotBeNull();
            gravityDlc.Title.Should().Be("Gravity Rush");
            gravityDlc.FinaleType.Should().Be("DLC • Spy Pack");
        }

        [Test]
        public void should_pair_ps_vita_subtitle_mismatch_unlock_key_theme_and_orphaned_dlc_entries()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntry(1031, out var vitaPlatform).Should().BeTrue();

            var datFile = new Controllarr.Core.Dat.DatFile
            {
                Id = 9003,
                Name = "Sony - PlayStation Vita",
                Category = "No-Intro"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Atelier Escha & Logy Plus - Alchemists of the Dusk Sky (Europe)",
                    RomName = "Atelier Escha & Logy Plus - Alchemists of the Dusk Sky (Europe).vpk",
                    Sha1 = "1111111111111111111111111111111111111112"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Atelier Escha & Logy Plus - Costumes - Happy Wedding & White Knight (Europe) (DLC)",
                    RomName = "Atelier Escha & Logy Plus - Costumes - Happy Wedding & White Knight (Europe) (DLC).vpk",
                    Sha1 = "2222222222222222222222222222222222222223"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Dead or Alive Xtreme 3 - Venus (Asia)",
                    RomName = "Dead or Alive Xtreme 3 - Venus (Asia).vpk",
                    Sha1 = "3333333333333333333333333333333333333334"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Dead or Alive Xtreme 3 - JP0106-PCSG00771_00-00DLC00210000000 (Asia) (DLC)",
                    RomName = "Dead or Alive Xtreme 3 - JP0106-PCSG00771_00-00DLC00210000000 (Asia) (DLC).vpk",
                    Sha1 = "4444444444444444444444444444444444444445"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Dead or Alive Xtreme 3 - Venus - Hatsune Miku Theme (Japan) (Theme)",
                    RomName = "Dead or Alive Xtreme 3 - Venus - Hatsune Miku Theme (Japan) (Theme).vpk",
                    Sha1 = "5555555555555555555555555555555555555556"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Gravity Rush (USA)",
                    RomName = "Gravity Rush (USA).vpk",
                    Sha1 = "6666666666666666666666666666666666666667"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Gravity Rush - Maid Pack (USA) (Unlock Key)",
                    RomName = "Gravity Rush - Maid Pack (USA) (Unlock Key).vpk",
                    Sha1 = "7777777777777777777777777777777777777778"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Lego Batman 2 (USA)",
                    RomName = "Lego Batman 2 (USA).vpk",
                    Sha1 = "8888888888888888888888888888888888888889"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Lego Batman - Villain Pack (USA) (DLC)",
                    RomName = "Lego Batman - Villain Pack (USA) (DLC).vpk",
                    Sha1 = "9999999999999999999999999999999999999990"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Nelke & The Legendary Alchemists - Ateliers of the New World - Pack 1 (Japan) (DLC)",
                    RomName = "Nelke & The Legendary Alchemists - Ateliers of the New World - Pack 1 (Japan) (DLC).vpk",
                    Sha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9003,
                    GameName = "Nelke & The Legendary Alchemists - Ateliers of the New World - Pack 2 (Japan) (DLC)",
                    RomName = "Nelke & The Legendary Alchemists - Ateliers of the New World - Pack 2 (Japan) (DLC).vpk",
                    Sha1 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { datFile });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(vitaPlatform.Slug, vitaPlatform.Name, vitaPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(vitaPlatform.CatalogId, Language.English, null);

            var atelierDlc = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Atelier Escha & Logy Plus - Costumes - Happy Wedding & White Knight"));
            atelierDlc.Should().NotBeNull();
            atelierDlc.Title.Should().Be("Atelier Escha & Logy Plus - Alchemists of the Dusk Sky");

            var doaDlc = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("JP0106-PCSG00771_00-00DLC00210000000"));
            doaDlc.Should().NotBeNull();
            doaDlc.Title.Should().Be("Dead or Alive Xtreme 3 - Venus");

            var doaTheme = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Hatsune Miku Theme"));
            doaTheme.Should().NotBeNull();
            doaTheme.Title.Should().Be("Dead or Alive Xtreme 3 - Venus");

            var unlockKey = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Maid Pack"));
            unlockKey.Should().NotBeNull();
            unlockKey.Title.Should().Be("Gravity Rush");
            unlockKey.FinaleType.Should().Be("DLC • Maid Pack");

            var legoDlc = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Villain Pack"));
            legoDlc.Should().BeNull();

            var nelke1 = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Pack 1 (Japan) (DLC)"));
            var nelke2 = tuple.Item2.FirstOrDefault(e => e.Overview.Contains("Pack 2 (Japan) (DLC)"));
            nelke1.Should().BeNull();
            nelke2.Should().BeNull();
        }

        [Test]
        public void should_group_xbox360_addons_by_title_id_and_avatar_marketplace()
        {
            var entries = new List<GameCatalogEntry>
            {
                new GameCatalogEntry
                {
                    Title = "Halo 3",
                    BaseTitle = "Halo 3",
                    NoIntroName = "Halo 3 (USA) (4D5307E6)",
                    RevisionTag = "Retail (v1.0)"
                },
                new GameCatalogEntry
                {
                    Title = "Heroic Map Pack",
                    BaseTitle = "Heroic Map Pack",
                    NoIntroName = "Heroic Map Pack (World) (4D5307E6) (Addon)",
                    RevisionTag = "Addon"
                },
                new GameCatalogEntry
                {
                    Title = "2016 Penguins Stanley Cup Tee",
                    BaseTitle = "2016 Penguins Stanley Cup Tee",
                    NoIntroName = "2016 Penguins Stanley Cup Tee (World) (373907D1) (Addon)",
                    RevisionTag = "Addon"
                },
                new GameCatalogEntry
                {
                    Title = "2017 Air Force Cap",
                    BaseTitle = "2017 Air Force Cap",
                    NoIntroName = "2017 Air Force Cap (World) (373907D1) (Addon)",
                    RevisionTag = "Addon"
                },
                new GameCatalogEntry
                {
                    Title = "2017 St Patricks Day Grn Chr Lep",
                    BaseTitle = "2017 St Patricks Day Grn Chr Lep",
                    NoIntroName = "2017 St Patricks Day Grn Chr Lep (World) (373907D1) (Addon)",
                    RevisionTag = "Addon"
                },
                new GameCatalogEntry
                {
                    Title = "Map Pack Alpha",
                    BaseTitle = "Map Pack Alpha",
                    NoIntroName = "Map Pack Alpha (World) (58410AAA) (Addon)",
                    RevisionTag = "Addon"
                },
                new GameCatalogEntry
                {
                    Title = "Map Pack Beta",
                    BaseTitle = "Map Pack Beta",
                    NoIntroName = "Map Pack Beta (World) (58410AAA) (Addon)",
                    RevisionTag = "Addon"
                }
            };

            GameCatalogProxy.PairDlcWithBaseGames(entries);

            entries.Should().HaveCount(2);
            entries[1].Title.Should().Be("Halo 3");
            entries[1].RevisionTag.Should().Be("DLC • Heroic Map Pack");
        }

        [Test]
        public void should_not_classify_game_boy_color_smdb_retail_entries_as_rom_hacks()
        {
            Subject.TryGetPlatformEntryBySlug("gbc", out var gbcPlatform).Should().BeTrue();

            var noIntroDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 10,
                Name = "Nintendo - Game Boy Color.dat",
                Category = "No-Intro"
            };
            var smdbDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 11,
                Name = "Game Boy Color SMDB.txt",
                Category = "SmokeMonster HTGDB / SMDB"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 10,
                    GameName = "Shantae (USA)",
                    RomName = "Shantae (USA).gbc",
                    Sha1 = "1111111111111111111111111111111111111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 11,
                    GameName = "Shantae (USA)",
                    RomName = "Shantae (USA).gbc",
                    SmdbPath = "Game Boy Color/1 USA - A-Z/Shantae (USA).gbc",
                    Sha1 = "1111111111111111111111111111111111111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 11,
                    GameName = "Wario Land 3 (World) (En,Ja)",
                    RomName = "Wario Land 3 (World) (En,Ja).gbc",
                    SmdbPath = "Game Boy Color/1 World/Wario Land 3 (World) (En,Ja).gbc",
                    Sha1 = "2222222222222222222222222222222222222222"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 11,
                    GameName = "Super Mario Land DX (World) (Color)",
                    RomName = "Super Mario Land DX (World) (Color).gbc",
                    SmdbPath = "Game Boy Color/4 Color Hacks/Super Mario Land DX (World) (Color).gbc",
                    Sha1 = "3333333333333333333333333333333333333333"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { noIntroDat, smdbDat });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(gbcPlatform.Slug, gbcPlatform.Name, gbcPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(gbcPlatform.CatalogId, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "Shantae" && e.RegionNumber == GameCatalogProxy.RegionUsa);
            tuple.Item2.Should().NotContain(e => e.Title == "Shantae" && e.RegionNumber == GameCatalogProxy.RegionRomHacks);
            tuple.Item2.Should().Contain(e => e.Title == "Wario Land 3" && e.RegionNumber == GameCatalogProxy.RegionUsa);
            tuple.Item2.Should().Contain(e => e.Title.Contains("Super Mario Land DX") && e.RegionNumber == GameCatalogProxy.RegionRomHacks);
        }

        [Test]
        public void should_not_confuse_gb_gbc_and_gba_platforms()
        {
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Tetris (USA).gb", "gb", "Game Boy").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Pokemon Crystal (USA).gbc", "gb", "Game Boy").Should().BeFalse();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Metroid Fusion (USA).gba", "gb", "Game Boy").Should().BeFalse();

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Pokemon Crystal (USA).gbc", "gbc", "Game Boy Color").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Tetris (USA).gb", "gbc", "Game Boy Color").Should().BeFalse();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Metroid Fusion (USA).gba", "gbc", "Game Boy Color").Should().BeFalse();

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Metroid Fusion (USA).gba", "gba", "Game Boy Advance").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Tetris (USA).gb", "gba", "Game Boy Advance").Should().BeFalse();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Pokemon Crystal (USA).gbc", "gba", "Game Boy Advance").Should().BeFalse();
        }

        [Test]
        public void should_expose_separate_nintendo_eshop_platforms()
        {
            var platforms = Subject.GetAllPlatforms(Language.English);

            platforms.Should().Contain(p => p.TitleSlug == "wiiware" && p.Title == "Nintendo WiiWare");
            platforms.Should().Contain(p => p.TitleSlug == "wiiueshop" && p.Title == "Nintendo Wii U eShop");
            platforms.Should().Contain(p => p.TitleSlug == "dsiware" && p.Title == "Nintendo DSi Shop");
            platforms.Should().Contain(p => p.TitleSlug == "3dseshop" && p.Title == "Nintendo 3DS eShop");
            platforms.Should().Contain(p => p.TitleSlug == "switcheshop" && p.Title == "Nintendo Switch eShop");
        }

        [Test]
        public void should_separate_eshop_titles_from_retail_in_gametdb_and_compatibility_validator()
        {
            Subject.TryGetPlatformEntry(1014, out var switchPlatform).Should().BeTrue();
            Subject.TryGetPlatformEntry(1055, out var switchEshopPlatform).Should().BeTrue();

            var sampleXml = @"<xml>
  <game name=""Super Mario Odyssey (USA)"">
    <id>AAACA</id>
    <type>Switch</type>
    <region>USA</region>
    <locale lang=""EN""><title>Super Mario Odyssey</title></locale>
    <rom crc=""AA110001"" name=""Super Mario Odyssey.xci"" size=""1000"" />
  </game>
  <game name=""Golf Story (USA)"">
    <id>ABABA</id>
    <type>eShop</type>
    <region>USA</region>
    <locale lang=""EN""><title>Golf Story</title></locale>
    <rom crc=""AA110002"" name=""Golf Story.nsp"" size=""1000"" />
  </game>
</xml>";

            var retailGames = Subject.ParseGameTdbXmlContent(switchPlatform, sampleXml, new HashSet<string>());
            retailGames.Should().ContainSingle(g => g.Title == "Super Mario Odyssey");
            retailGames.Should().NotContain(g => g.Title == "Golf Story");

            var eshopGames = Subject.ParseGameTdbXmlContent(switchEshopPlatform, sampleXml, new HashSet<string>());
            eshopGames.Should().ContainSingle(g => g.Title == "Golf Story");
            eshopGames.Should().NotContain(g => g.Title == "Super Mario Odyssey");

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Golf Story (eShop).nsp", "switcheshop", "Nintendo Switch eShop").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Golf Story (eShop).nsp", "switch", "Nintendo Switch").Should().BeFalse();

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Cave Story (WiiWare).wad", "wiiware", "Nintendo WiiWare").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Cave Story (WiiWare).wad", "wii", "Nintendo Wii").Should().BeFalse();

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Shantae (DSiWare).nds", "dsiware", "Nintendo DSi Shop").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Shantae (DSiWare).nds", "nds", "Nintendo DS").Should().BeFalse();

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Pushmo (3DS eShop).cia", "3dseshop", "Nintendo 3DS eShop").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Pushmo (3DS eShop).cia", "3ds", "Nintendo 3DS").Should().BeFalse();

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Fast Racing NEO (Wii U eShop).wux", "wiiueshop", "Nintendo Wii U eShop").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Fast Racing NEO (Wii U eShop).wux", "wiiu", "Nintendo Wii U").Should().BeFalse();
        }

        [Test]
        public void should_not_classify_switch_or_atlas_games_as_magazines_and_books()
        {
            Controllarr.Core.Games.RegionHelper.IsMagazineOrBook("Starlink - Battle for Atlas (USA)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsMagazineOrBook("Storybook Brawl (USA)").Should().BeFalse();

            Subject.TryGetPlatformEntry(1055, out var switchEshopPlatform).Should().BeTrue();
            var entry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchEshopPlatform, "Pocket Dictionary (USA)", 2020, "GameTDB");
            entry.Should().NotBeNull();
            entry.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
        }

        [Test]
        public void should_still_load_gametdb_switch_eshop_catalog_when_nswdb_times_out()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntry(1055, out var switchEshopPlatform).Should().BeTrue();

            using var zipStream = new System.IO.MemoryStream();
            using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                var entry = archive.CreateEntry("switchtdb.xml");
                using var writer = new System.IO.StreamWriter(entry.Open());
                writer.Write(@"<xml>
  <game name=""Golf Story (USA)"">
    <id>ABABA</id>
    <type>eShop</type>
    <region>USA</region>
    <locale lang=""EN""><title>Golf Story</title></locale>
    <rom crc=""BB110001"" name=""Golf Story.nsp"" size=""1000"" />
  </game>
  <game name=""Hollow Knight (USA)"">
    <id>ABABB</id>
    <type>eShop</type>
    <region>USA</region>
    <locale lang=""EN""><title>Hollow Knight</title></locale>
    <rom crc=""BB110002"" name=""Hollow Knight.nsp"" size=""1000"" />
  </game>
</xml>");
            }

            var zipBytes = zipStream.ToArray();

            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .Setup(c => c.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.ToString().Contains("nswdb.com"))))
                .Throws(new System.TimeoutException("NSWDB timed out"));

            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .SetupSequence(c => c.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.ToString().Contains("switchtdb.zip"))))
                .Throws(new System.TimeoutException("Transient timeout"))
                .Returns(new Controllarr.Common.Http.HttpResponse(
                    new Controllarr.Common.Http.HttpRequest("https://www.gametdb.com/switchtdb.zip"),
                    new Controllarr.Common.Http.HttpHeader(),
                    zipBytes));

            var tuple = Subject.GetSeriesInfo(switchEshopPlatform.CatalogId, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "Golf Story");
            tuple.Item2.Should().Contain(e => e.Title == "Hollow Knight");
        }

        [Test]
        public void should_route_wiiu_eshop_and_retail_in_gametdb_and_include_updates_and_custom_types()
        {
            Subject.TryGetPlatformEntryBySlug("wiiu", out var retailWiiU).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("wiiueshop", out var eshopWiiU).Should().BeTrue();

            var xml = @"<xml>
  <game name=""Mario Kart 8 (USA)""><id>AMKE01</id><type>WiiU</type><region>USA</region><locale lang=""EN""><title>Mario Kart 8</title></locale><rom crc=""CC110001"" name=""Mario Kart 8.wud"" size=""1000"" /></game>
  <game name=""Fast Racing NEO (USA)""><id>AFRE01</id><type>eShop</type><region>USA</region><locale lang=""EN""><title>Fast Racing NEO</title></locale><rom crc=""CC110002"" name=""Fast Racing NEO.wua"" size=""1000"" /></game>
  <game name=""Mario Kart 8 Update (USA)""><id>0005000E1010EC00</id><type>WiiU</type><region>USA</region><locale lang=""EN""><title>Mario Kart 8 Update</title></locale><rom crc=""CC110003"" name=""MK8 Update.wua"" size=""1000"" /></game>
  <game name=""Custom Theme (USA)""><id>CUST</id><type>CUSTOM</type><region>USA</region><locale lang=""EN""><title>Custom Theme</title></locale><rom crc=""CC110005"" name=""Custom Theme.wua"" size=""1000"" /></game>
  <game name=""Wii U System Menu (USA)""><id>0005001010040100</id><type>System</type><region>USA</region><locale lang=""EN""><title>Wii U System Menu</title></locale><rom crc=""CC110006"" name=""SystemMenu.wua"" size=""1000"" /></game>
  <game name=""Wii U Shared Data (USA)""><id>0005001B10056000</id><type>WiiU</type><region>USA</region><locale lang=""EN""><title>Wii U Shared Data</title></locale><rom crc=""CC110007"" name=""SharedData.wua"" size=""1000"" /></game>
</xml>";

            var retailGames = Subject.ParseGameTdbXmlContent(retailWiiU, xml, new HashSet<string>());
            retailGames.Should().Contain(g => g.Title == "Mario Kart 8" && !GameCatalogProxy.IsUpdateVersion(g.RevisionTag, g.NoIntroName));
            retailGames.Should().Contain(g => g.TitleId == "0005000E1010EC00" && GameCatalogProxy.IsPatchUpdateVersion(g.RevisionTag, g.NoIntroName));
            retailGames.Should().NotContain(g => g.Title == "Fast Racing NEO");
            retailGames.Should().NotContain(g => g.Title == "Custom Theme");
            retailGames.Should().NotContain(g => g.TitleId == "0005001010040100" || g.TitleId == "0005001B10056000");

            GameCatalogProxy.PairDlcWithBaseGames(retailGames);
            retailGames.Should().Contain(g => g.Title == "Mario Kart 8" && g.TitleId == "0005000E1010EC00");

            var eshopGames = Subject.ParseGameTdbXmlContent(eshopWiiU, xml, new HashSet<string>());
            eshopGames.Should().Contain(g => g.Title == "Fast Racing NEO");
            eshopGames.Should().Contain(g => g.Title == "Custom Theme" && g.RegionNumber == GameCatalogProxy.RegionRomHacks);
            eshopGames.Should().NotContain(g => g.Title == "Mario Kart 8");
            eshopGames.Should().NotContain(g => g.TitleId == "0005000E1010EC00");
            eshopGames.Should().NotContain(g => g.TitleId == "0005001010040100" || g.TitleId == "0005001B10056000");
        }

        [Test]
        public void should_not_misclassify_retail_eshop_titles_by_title_words()
        {
            Controllarr.Core.Games.RegionHelper.IsUnlicensed("Shantae and the Pirates Curse (World)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsUnlicensed("Family Pirate Party (USA)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsUnlicensed("Action 52 (USA) (Pirate)").Should().BeTrue();

            Controllarr.Core.Games.RegionHelper.IsRomHackOrTranslation("Rogue Trooper Redux (World)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsRomHackOrTranslation("Rigid Force Redux (World)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsRomHackOrTranslation("Super Metroid (USA) (Redux)").Should().BeTrue();

            Controllarr.Core.Games.RegionHelper.IsMagazineOrBook("Simple Series Vol. 1 - The Block Kuzushi neo (Japan)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsMagazineOrBook("Hellokids - Vol. 1 - Coloring and Painting! (Europe)").Should().BeFalse();

            Controllarr.Core.Games.RegionHelper.IsTestOrUtility("Codebreaker Puzzle 1000! ENG & JAN (World)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsTestOrUtility("Just 1 Minute! Memory Test with Masterpieces (Japan)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsTestOrUtility("Photographic Memory Test (World)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsTestOrUtility("Memory Test").Should().BeTrue();
        }

        [Test]
        public void should_skip_redundant_libretro_dat_and_tosec_and_retire_gametdb_for_authoritative_platforms()
        {
            GameCatalogProxy.GetGameTdbUrl("gamecube").Should().Be("https://www.gametdb.com/wiitdb.zip");
            GameCatalogProxy.GetGameTdbUrl("wii").Should().Be("https://www.gametdb.com/wiitdb.zip");
            GameCatalogProxy.GetGameTdbUrl("nds").Should().Be("https://www.gametdb.com/dstdb.zip");
            GameCatalogProxy.GetGameTdbUrl("dsiware").Should().Be("https://www.gametdb.com/dstdb.zip");
            GameCatalogProxy.GetGameTdbUrl("3ds").Should().Be("https://www.gametdb.com/3dstdb.zip");
            GameCatalogProxy.GetGameTdbUrl("ps3").Should().Be("https://www.gametdb.com/ps3tdb.zip");

            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntry(1001, out var nesPlatform).Should().BeTrue();

            var requestedUrls = new List<string>();
            const string noIntroNesDat = @"clrmamepro (
	name ""Nintendo - Nintendo Entertainment System""
)
game (
	name ""Super Mario Bros. (World)""
	rom ( name ""Super Mario Bros. (World).nes"" size 40976 crc D445F698 md5 811B027EAF99C2DEF7B933C5208636DE sha1 EA343F4E445A9050D4B4FBAC2C77D0693B1D0922 )
)";

            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .Setup(c => c.Execute(Moq.It.IsAny<Controllarr.Common.Http.HttpRequest>()))
                .Returns((Controllarr.Common.Http.HttpRequest req) =>
                {
                    var url = req.Url.ToString();
                    requestedUrls.Add(url);

                    if (url.Contains("/metadat/no-intro/", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), noIntroNesDat);
                    }

                    return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), string.Empty, System.Net.HttpStatusCode.NotFound);
                });

            var synced = Subject.SyncPlatformDatCatalogs(nesPlatform.CatalogId, forceRefresh: true);

            synced.Should().BeGreaterThan(0);
            requestedUrls.Should().NotContain(u => u.Contains("/metadat/redump/", System.StringComparison.OrdinalIgnoreCase));
            requestedUrls.Should().Contain(u => u.Contains("/metadat/tosec/", System.StringComparison.OrdinalIgnoreCase));
            requestedUrls.Should().NotContain(u => u.Contains("/dat/", System.StringComparison.OrdinalIgnoreCase));
        }

        [Test]
        public void should_bypass_remote_archive_cache_when_force_refresh_is_requested()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntry(1014, out var switchPlatform).Should().BeTrue();

            var nswdbXmlV1 = @"<releases><release><name>Test Switch Game One</name><region>USA</region><imgcrc>11223344</imgcrc><type>1</type></release></releases>";
            var nswdbXmlV2 = @"<releases><release><name>Test Switch Game Two</name><region>USA</region><imgcrc>55667788</imgcrc><type>1</type></release></releases>";

            var nswdbFetches = 0;
            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .Setup(c => c.Execute(Moq.It.IsAny<Controllarr.Common.Http.HttpRequest>()))
                .Returns((Controllarr.Common.Http.HttpRequest req) =>
                {
                    if (req.Url.ToString().Contains("nswdb.com"))
                    {
                        nswdbFetches++;
                        var payload = nswdbFetches == 1 ? nswdbXmlV1 : nswdbXmlV2;
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), System.Text.Encoding.UTF8.GetBytes(payload));
                    }

                    return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), System.Array.Empty<byte>(), System.Net.HttpStatusCode.NotFound);
                });

            Subject.SyncPlatformDatCatalogs(switchPlatform.CatalogId, forceRefresh: false);
            Subject.SyncPlatformDatCatalogs(switchPlatform.CatalogId, forceRefresh: true);

            nswdbFetches.Should().Be(2);
            var refreshed = Subject.GetSeriesInfo(switchPlatform.CatalogId, Language.English, null);
            refreshed.Item2.Should().Contain(g => g.Title == "Test Switch Game Two");
        }

        [Test]
        public void should_include_all_new_console_handheld_and_addon_platforms_with_dat_feeds()
        {
            var expectedNewSlugs = new[]
            {
                "neogeocd", "supergrafx", "ws", "ngp",
                "sg1000", "cd32", "pico", "beena", "arcadia2001", "scv", "cassettevision",
                "loopy", "pv1000", "superacan", "vc4000", "studio2", "gx4000", "videopacplus",
                "creativision", "vsmile", "zeebo", "picno",
                "xbox360digital", "ps3psn", "psppsn",
                "supervision", "gamecom", "adventurevision", "gamemaster", "gp32",
                "arduboy", "gameandwatch", "leapster", "pocketchallengev2",
                "sufamiturbo", "ereader"
            };

            var proxySlugs = Subject.GetAllPlatforms(Language.English).Select(p => p.TitleSlug).ToHashSet();
            var catalogServiceSlugs = new Controllarr.Core.Games.PlatformCatalogService().GetAll().Select(p => p.Slug).ToHashSet();

            foreach (var slug in expectedNewSlugs)
            {
                proxySlugs.Should().Contain(slug, $"GameCatalogProxy should define '{slug}'");
                catalogServiceSlugs.Should().Contain(slug, $"PlatformCatalogService should define '{slug}'");
                Controllarr.Core.Games.PlatformCatalogService.KnownPlatformSlugs.Should().Contain(slug);
            }

            Subject.InferPlatformForText("Sony - PlayStation 3 (PSN)")?.Slug.Should().Be("ps3psn");
            Subject.InferPlatformForText("SNK - Neo Geo CD")?.Slug.Should().Be("neogeocd");
            Subject.InferPlatformForText("Microsoft - Xbox 360 (Digital)")?.Slug.Should().Be("xbox360digital");
            Subject.InferPlatformForText("NEC - PC Engine SuperGrafx")?.Slug.Should().Be("supergrafx");
            Subject.InferPlatformForText("Epoch - Super Cassette Vision")?.Slug.Should().Be("scv");
            Subject.InferPlatformForText("Philips - Videopac+")?.Slug.Should().Be("videopacplus");

            var requestedUrls = new List<string>();
            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .Setup(c => c.Execute(Moq.It.IsAny<Controllarr.Common.Http.HttpRequest>()))
                .Returns((Controllarr.Common.Http.HttpRequest req) =>
                {
                    requestedUrls.Add(req.Url.ToString());
                    return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), System.Array.Empty<byte>(), System.Net.HttpStatusCode.NotFound);
                });

            Subject.TryGetPlatformEntryBySlug("xbox360digital", out var x360d).Should().BeTrue();
            Subject.SyncPlatformDatCatalogs(x360d.CatalogId, forceRefresh: true);
            requestedUrls.Should().Contain(u => u.Contains("Microsoft%20-%20Xbox%20360%20(Digital).dat"));
            requestedUrls.Should().Contain(u => u.Contains("Games%20on%20Demand).dat"));

            requestedUrls.Clear();
            Subject.TryGetPlatformEntryBySlug("neogeocd", out var ngcd).Should().BeTrue();
            Subject.SyncPlatformDatCatalogs(ngcd.CatalogId, forceRefresh: true);
            requestedUrls.Should().Contain(u => u.Contains("metadat/redump/SNK%20-%20Neo%20Geo%20CD.dat"));

            requestedUrls.Clear();
            Subject.TryGetPlatformEntryBySlug("gameandwatch", out var gw).Should().BeTrue();
            Subject.SyncPlatformDatCatalogs(gw.CatalogId, forceRefresh: true);
            requestedUrls.Should().Contain(u => u.Contains("dat/Handheld%20Electronic%20Game.dat"));

            requestedUrls.Clear();
            Subject.TryGetPlatformEntryBySlug("gx4000", out var gx).Should().BeTrue();
            Subject.SyncPlatformDatCatalogs(gx.CatalogId, forceRefresh: true);
            requestedUrls.Should().Contain(u => u.Contains("metadat/tosec/Amstrad%20-%20GX4000.dat"));
        }

        [Test]
        public void should_normalize_base_v1_versions_and_preserve_alt_or_edition_qualifiers()
        {
            Subject.TryGetPlatformEntryBySlug("gb", out var gbPlatform).Should().BeTrue();

            var v10 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Tetris (World) (v1.0)", 1989, "No-Intro");
            var v100 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Tetris (World) (v1.00)", 1989, "No-Intro");
            var ver10 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Tetris (World) (Version 1.0)", 1989, "No-Intro");
            var altV1 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Tetris (USA) (v1.0) (Alt)", 1989, "No-Intro");
            var sgb = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Donkey Kong (World) (SGB Enhanced)", 1994, "No-Intro");
            var playersChoice = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Tetris (World) (Player's Choice)", 1989, "No-Intro");
            var revAlt = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Link's Awakening (USA) (Rev 1) (Alt 2)", 1993, "No-Intro");

            v10.RevisionTag.Should().Be("Retail (v1.0)");
            v100.RevisionTag.Should().Be("Retail (v1.0)");
            ver10.RevisionTag.Should().Be("Retail (v1.0)");
            altV1.RevisionTag.Should().Be("v1.0 • Alt");
            sgb.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            sgb.RevisionTag.Should().Be("SGB Enhanced");
            playersChoice.RevisionTag.Should().Be("Player's Choice");
            revAlt.RevisionTag.Should().Be("Rev 1 • Alt 2");
        }

        [Test]
        public void should_disambiguate_distinct_hash_entries_colliding_on_same_region_and_base_version()
        {
            var existing = new GameCatalogEntry
            {
                Title = "Rayman",
                BaseTitle = "Rayman",
                NoIntroName = "Rayman (Europe) (En,Fr,De)",
                RegionNumber = GameCatalogProxy.RegionEurope,
                RevisionTag = "Retail (v1.0)",
                ExpectedSha1 = "1111111111111111111111111111111111111111"
            };

            var candidate = new GameCatalogEntry
            {
                Title = "Rayman",
                BaseTitle = "Rayman",
                NoIntroName = "Rayman (Europe) (En,Es,It)",
                RegionNumber = GameCatalogProxy.RegionEurope,
                RevisionTag = "Retail (v1.0)",
                ExpectedSha1 = "2222222222222222222222222222222222222222"
            };

            var list = new List<GameCatalogEntry> { existing };
            GameCatalogProxy.DisambiguateCollidingEntries(existing, candidate, list, "rayman");

            existing.RevisionTag.Should().Be("Retail (v1.0) • En,Fr,De");
            candidate.RevisionTag.Should().Be("Retail (v1.0) • En,Es,It");
        }

        [Test]
        public void should_have_canonical_console_image_and_png_asset_for_every_built_in_platform()
        {
            var platforms = GameCatalogProxy.GetBuiltInPlatforms();
            platforms.Should().HaveCount(98);

            var dir = new System.IO.DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            string consoleAssetDir = null;
            while (dir != null)
            {
                var candidate = System.IO.Path.Combine(dir.FullName, "frontend", "public", "Content", "Images", "Consoles");
                if (System.IO.Directory.Exists(candidate))
                {
                    consoleAssetDir = candidate;
                    break;
                }

                dir = dir.Parent;
            }

            consoleAssetDir.Should().NotBeNull("expected to locate frontend/public/Content/Images/Consoles asset folder");

            foreach (var platform in platforms)
            {
                var expectedUrl = $"/Content/Images/Consoles/{platform.Slug.ToLowerInvariant()}.png";
                var info = Subject.GetSeriesInfo(platform.CatalogId, Language.English, "standard");

                info.Item1.Images.Should().Contain(i => i.CoverType == Controllarr.Core.MediaCover.MediaCoverTypes.Poster && i.Url == expectedUrl && i.RemoteUrl == expectedUrl);
                info.Item1.Images.Should().Contain(i => i.CoverType == Controllarr.Core.MediaCover.MediaCoverTypes.Banner && i.Url == expectedUrl && i.RemoteUrl == expectedUrl);

                var assetPath = System.IO.Path.Combine(consoleAssetDir, $"{platform.Slug.ToLowerInvariant()}.png");
                System.IO.File.Exists(assetPath).Should().BeTrue($"missing console image PNG for {platform.Name} ({platform.Slug})");
            }
        }

        [Test]
        public void should_heal_missing_external_uppercase_and_legacy_slug_platform_images()
        {
            var emptyImages = new List<Controllarr.Core.MediaCover.MediaCover>();
            GameCatalogProxy.EnsureCanonicalPlatformImages(1003, "snes", "Super Nintendo Entertainment System", emptyImages).Should().BeTrue();
            emptyImages.Should().Contain(i => i.CoverType == Controllarr.Core.MediaCover.MediaCoverTypes.Poster && i.RemoteUrl == "/Content/Images/Consoles/snes.png");
            emptyImages.Should().Contain(i => i.CoverType == Controllarr.Core.MediaCover.MediaCoverTypes.Banner && i.RemoteUrl == "/Content/Images/Consoles/snes.png");

            var staleImages = new List<Controllarr.Core.MediaCover.MediaCover>
            {
                new(Controllarr.Core.MediaCover.MediaCoverTypes.Poster, "/MediaCover/1/poster.jpg") { RemoteUrl = "https://example.com/old.jpg" },
                new(Controllarr.Core.MediaCover.MediaCoverTypes.Fanart, "/MediaCover/1/fanart.jpg") { RemoteUrl = "https://example.com/fanart.jpg" }
            };
            GameCatalogProxy.EnsureCanonicalPlatformImages(1022, "ps1", "Sony PlayStation", staleImages).Should().BeTrue();
            staleImages.Should().NotContain(i => i.CoverType == Controllarr.Core.MediaCover.MediaCoverTypes.Fanart);
            staleImages.Should().ContainSingle(i => i.CoverType == Controllarr.Core.MediaCover.MediaCoverTypes.Poster && i.Url == "/Content/Images/Consoles/ps1.png" && i.RemoteUrl == "/Content/Images/Consoles/ps1.png");

            var legacySlugImages = new List<Controllarr.Core.MediaCover.MediaCover>();
            GameCatalogProxy.EnsureCanonicalPlatformImages(0, "super-nintendo-entertainment-system", "Super Nintendo Entertainment System", legacySlugImages).Should().BeTrue();
            legacySlugImages.Should().Contain(i => i.CoverType == Controllarr.Core.MediaCover.MediaCoverTypes.Poster && i.RemoteUrl == "/Content/Images/Consoles/snes.png");

            var uppercaseImages = new List<Controllarr.Core.MediaCover.MediaCover>
            {
                new(Controllarr.Core.MediaCover.MediaCoverTypes.Poster, "/Content/Images/Consoles/NES.png") { RemoteUrl = "/Content/Images/Consoles/NES.png" },
                new(Controllarr.Core.MediaCover.MediaCoverTypes.Banner, "/Content/Images/Consoles/NES.png") { RemoteUrl = "/Content/Images/Consoles/NES.png" }
            };
            GameCatalogProxy.EnsureCanonicalPlatformImages(1001, "nes", "Nintendo Entertainment System", uppercaseImages).Should().BeTrue();
            uppercaseImages.Should().OnlyContain(i => i.Url == "/Content/Images/Consoles/nes.png" && i.RemoteUrl == "/Content/Images/Consoles/nes.png");
            GameCatalogProxy.EnsureCanonicalPlatformImages(1001, "nes", "Nintendo Entertainment System", uppercaseImages).Should().BeFalse();
        }

        [Test]
        public void should_throw_series_not_found_for_unknown_platform_id_instead_of_creating_synthetic_platform()
        {
            System.Action act = () => Subject.GetSeriesInfo(821058, Language.English, null);
            act.Should().Throw<Controllarr.Core.Exceptions.SeriesNotFoundException>();

            Subject.SearchForNewSeries("catalog:821058", Language.English).Should().BeEmpty();

            var legacyInfo = Subject.GetSeriesInfo(266189, Language.English, null);
            legacyInfo.Item1.Title.Should().Be("The Blacklist");
            Subject.SearchForNewSeries("catalog:266189", Language.English)
                .Should().ContainSingle(s => s.Title == "The Blacklist");
        }

        [Test]
        public void should_not_return_unrecognized_dat_entries_as_snes_games_in_search()
        {
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.SearchByName("Jupiter Ace", Moq.It.IsAny<int>()))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 999,
                        GameName = "Jupiter Ace Games",
                        RomName = "Jupiter Ace Games.tap",
                        SmdbPath = "Jupiter Ace/Jupiter Ace Games.tap"
                    }
                });

            var results = Subject.SearchForNewSeries("Jupiter Ace", Language.English);

            results.Should().BeEmpty();
        }

        [Test]
        public void should_keep_gb_retail_separate_from_hacks_skip_tosec_when_nointro_present_and_avoid_doubled_hack_versions()
        {
            Subject.TryGetPlatformEntryBySlug("gb", out var gbPlatform).Should().BeTrue();

            var noIntroDat = @"
game (
	name ""Pokemon - Red Version (USA, Europe) (SGB Enhanced)""
	rom ( name ""Pokemon - Red Version (USA, Europe) (SGB Enhanced).gb"" size 1048576 crc 9F7FDD53 )
)
game (
	name ""Castlevania - The Adventure (USA)""
	rom ( name ""Castlevania - The Adventure (USA).gb"" size 65536 crc 42544234 )
)";
            var tosecDat = @"
game (
	name ""Pokemon - Red Version (USA, Europe)[b2]""
	rom ( name ""Pokemon - Red Version (USA, Europe)[b2].gb"" size 1048576 crc AAAAAAAA )
)
game (
	name ""Supplemental Archive Entry (USA)""
	rom ( name ""Supplemental Archive Entry (USA).gb"" size 65536 crc BBBBBBBB )
)";
            var hacksDat = @"
game (
	name ""Heracles no Eikou - Ugokidashita Kamigami (Japan) [T-En by aishsha]""
	rom ( name ""Heracles no Eikou - Ugokidashita Kamigami (Japan).gb"" size 262144 crc D51370EF )
)";
            var smdb = string.Join("\n", new[]
            {
                "1111111111111111111111111111111111111111111111111111111111111111\tGame Boy/4 Hacks/Castlevania - The Adventure (Graphics Improved Hack) [S].gb\t1111111111111111111111111111111111111111\t11111111111111111111111111111111\t11111111",
                "2222222222222222222222222222222222222222222222222222222222222222\tGame Boy/4 Hacks/Castlevania - The Adventure (Speed (V1.1) Hack) [S].gb\t2222222222222222222222222222222222222222\t22222222222222222222222222222222\t22222222",
                "3333333333333333333333333333333333333333333333333333333333333333\tGame Boy/3 Super Game Boy Enhanced/GBC Only/Azure Dreams (USA) (SGB Enhanced) (GB Compatible).gbc\t3333333333333333333333333333333333333333\t33333333333333333333333333333333\t33333333",
                "4444444444444444444444444444444444444444444444444444444444444444\tGame Boy/3 GBC with GB Compatibility - Black Carts/1 USA/Antz (USA) (GB Compatible).gbc\t4444444444444444444444444444444444444444\t44444444444444444444444444444444\t44444444"
            });

            var requestedUrls = new List<string>();
            var httpMock = Mocker.GetMock<Controllarr.Common.Http.IHttpClient>();
            httpMock
                .Setup(c => c.Execute(Moq.It.IsAny<Controllarr.Common.Http.HttpRequest>()))
                .Returns((Controllarr.Common.Http.HttpRequest r) =>
                {
                    var uri = r.Url.FullUri;
                    requestedUrls.Add(uri);
                    if (uri.Contains("metadat/no-intro/"))
                    {
                        return new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), noIntroDat);
                    }

                    if (uri.Contains("metadat/tosec/"))
                    {
                        return new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), tosecDat);
                    }

                    if (uri.Contains("metadat/hacks/"))
                    {
                        return new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), hacksDat);
                    }

                    if (uri.Contains("Game%20Boy%20SMDB.txt"))
                    {
                        return new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), smdb);
                    }

                    return new Controllarr.Common.Http.HttpResponse(r, new Controllarr.Common.Http.HttpHeader(), string.Empty);
                });

            Subject.InvalidatePlatformCache(1009);
            var tuple = Subject.GetSeriesInfo(1009, Language.English, null);

            // Uses Game Boy SMDB.txt (not EverDrive GB SMDB) and ingests unique hashed TOSEC entries without duplicating retail or [b2] dumps
            requestedUrls.Should().Contain(u => u.Contains("Game%20Boy%20SMDB.txt"));
            requestedUrls.Should().NotContain(u => u.Contains("EverDrive%20GB%20SMDB.txt"));
            requestedUrls.Should().Contain(u => u.Contains("metadat/tosec/"));
            tuple.Item2.Should().ContainSingle(e => e.Title.Contains("Supplemental Archive Entry"));
            tuple.Item2.Should().NotContain(e => e.Title.Contains("[b2]"));

            // Excludes .gbc / GBC Only / Black Carts from monochrome GB
            tuple.Item2.Should().NotContain(e => e.Title == "Azure Dreams");
            tuple.Item2.Should().NotContain(e => e.Title == "Antz");

            // Official (SGB Enhanced) stays in Retail USA, never ROM Hacks
            tuple.Item2.Should().Contain(e => e.Title == "Pokemon - Red Version" && e.RegionNumber == GameCatalogProxy.RegionUsa && e.FinaleType == "SGB Enhanced");
            tuple.Item2.Should().NotContain(e => e.Title == "Pokemon - Red Version" && e.RegionNumber == GameCatalogProxy.RegionRomHacks);

            // Retail Castlevania is preserved even though Castlevania hacks exist
            tuple.Item2.Should().Contain(e => e.Title == "Castlevania - The Adventure" && e.RegionNumber == GameCatalogProxy.RegionUsa);

            // ROM Hacks have clean, non-doubled version descriptors
            var castlevaniaHacks = tuple.Item2.Where(e => e.Title == "Castlevania - The Adventure" && e.RegionNumber == GameCatalogProxy.RegionRomHacks).ToList();
            castlevaniaHacks.Should().Contain(e => e.FinaleType == "Graphics Improved Hack");
            castlevaniaHacks.Should().Contain(e => e.FinaleType == "Speed (V1.1) Hack");
            castlevaniaHacks.Should().NotContain(e => e.FinaleType.Contains("Hack • Hack") || e.FinaleType.Contains("• !"));

            var translationHack = tuple.Item2.FirstOrDefault(e => e.Title.Contains("Heracles no Eikou") && e.RegionNumber == GameCatalogProxy.RegionTranslations);
            translationHack.Should().NotBeNull();
            translationHack.FinaleType.Should().Be("T-En by aishsha");

            // Bad dumps and TOSEC tags are properly handled
            GameCatalogProxy.IsValidGameTitle("Tetris (World)[b2]").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Tetris (World)[o]").Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle("Tetris (World)[u]").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsRomHackOrTranslation("Asterix (Europe)[tr pt Guto]").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsRomHackOrTranslation("Addams Family (USA)[t]").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsRomHackOrTranslation("Caveman (J) T+Eng v1").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsRomHackOrTranslation("Booby Boys (english translation)").Should().BeTrue();
            Controllarr.Core.Games.RegionHelper.IsUnlicensed("Dragon Ball (Taiwan)[p]").Should().BeTrue();
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("gb", "Game Boy/3 GBC with GB Compatibility - Black Carts/1 USA/Antz (USA).gbc", "Antz (USA).gbc").Should().BeTrue();
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("gbc", "Game Boy/3 GBC with GB Compatibility - Black Carts/1 USA/Antz (USA).gbc", "Antz (USA).gbc").Should().BeFalse();
        }

        [Test]
        public void should_never_populate_bios_firmware_or_boot_roms_as_platform_games()
        {
            Subject.TryGetPlatformEntryBySlug("nds", out var ndsPlatform).Should().BeTrue();

            var datFile = new Controllarr.Core.Dat.DatFile
            {
                Id = 9201,
                Name = "Nintendo - Nintendo DS (No-Intro)",
                Category = "No-Intro"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9201,
                    GameName = "[BIOS] Nintendo DS ARM7 (World)",
                    RomName = "bios7.bin",
                    Sha1 = "1111111111111111111111111111111111111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9201,
                    GameName = "Nintendo DS Firmware (World)",
                    RomName = "firmware.bin",
                    Sha1 = "2222222222222222222222222222222222222222"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9201,
                    GameName = "Nintendo DS BootROM (World)",
                    RomName = "nds_boot.bin",
                    Sha1 = "3333333333333333333333333333333333333333"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9201,
                    GameName = "Atari 5200 BIOS (USA)",
                    RomName = "5200.rom",
                    Sha1 = "4444444444444444444444444444444444444444"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9201,
                    GameName = "Mario Kart DS (USA)",
                    RomName = "Mario Kart DS (USA).nds",
                    Sha1 = "5555555555555555555555555555555555555555"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { datFile });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(ndsPlatform.Slug, ndsPlatform.Name, ndsPlatform.LibretroSystemName))
                .Returns(datEntries);

            Subject.InvalidatePlatformCache(ndsPlatform.CatalogId);
            var tuple = Subject.GetSeriesInfo(ndsPlatform.CatalogId, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "Mario Kart DS");
            tuple.Item2.Should().NotContain(e => e.RegionNumber == GameCatalogProxy.RegionBios);
            tuple.Item2.Should().NotContain(e => e.Title.Contains("Firmware", System.StringComparison.OrdinalIgnoreCase));
            tuple.Item2.Should().NotContain(e => e.Title.Contains("BootROM", System.StringComparison.OrdinalIgnoreCase));
            tuple.Item2.Should().NotContain(e => e.Title.Contains("BIOS", System.StringComparison.OrdinalIgnoreCase));
            tuple.Item2.Should().NotContain(e => e.Title.Contains("ARM7", System.StringComparison.OrdinalIgnoreCase));
        }

        [Test]
        public void should_split_translations_into_dedicated_region_for_all_platforms()
        {
            Subject.TryGetPlatformEntryBySlug("snes", out var snesPlatform).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("gb", out var gbPlatform).Should().BeTrue();

            var searchResults = Subject.SearchForNewSeries("SNES", Language.English);
            searchResults.First().Seasons.Should().Contain(s => s.RegionNumber == GameCatalogProxy.RegionTranslations && s.Title == "Translations");

            var snesTrans = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(snesPlatform, "Bahamut Lagoon (Japan) [T-En by DeJap]", 1996, "ROM Hacks");
            var gbTrans = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Kaeru no Tame ni Kane wa Naru (Japan) (English Translation)", 1992, "SmokeMonster HTGDB / SMDB");
            var snesHack = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(snesPlatform, "Super Mario World (USA) (Kaizo)", 1991, "ROM Hacks");
            var gbHack = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(gbPlatform, "Pokemon Red (USA) (Color Hack)", 1998, "SmokeMonster HTGDB / SMDB");

            snesTrans.RegionNumber.Should().Be(GameCatalogProxy.RegionTranslations);
            gbTrans.RegionNumber.Should().Be(GameCatalogProxy.RegionTranslations);
            snesHack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            gbHack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);

            GameCatalogProxy.GetRegionDisplayName(GameCatalogProxy.RegionRomHacks).Should().Be("ROM Hacks");
            GameCatalogProxy.GetRegionDisplayName(GameCatalogProxy.RegionTranslations).Should().Be("Translations");
            GameCatalogProxy.GetRegionFolderName(GameCatalogProxy.RegionTranslations).Should().Be("Translations");
        }

        [Test]
        public void should_rank_higher_versions_above_v1_and_pre_releases()
        {
            GameCatalogProxy.GetRevisionSortOrder("Demo").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("Retail (v1.0)"));
            GameCatalogProxy.GetRevisionSortOrder("Retail (v1.0)").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("Rev 1"));
            GameCatalogProxy.GetRevisionSortOrder("Retail (v1.0)").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("v1.1"));
            GameCatalogProxy.GetRevisionSortOrder("Rev 1").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("v2"));
            GameCatalogProxy.GetRevisionSortOrder("v1.1").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("v2"));
            GameCatalogProxy.GetRevisionSortOrder("v1.1").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("v2.0"));
        }

        [Test]
        public void should_group_aftermarket_and_homebrew_into_unified_region_with_distinct_version_labels()
        {
            Subject.TryGetPlatformEntryBySlug("nes", out var nesPlatform).Should().BeTrue();

            var searchResults = Subject.SearchForNewSeries("NES", Language.English);
            searchResults.First().Seasons.Should().Contain(s => s.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew && s.Title == "Aftermarket & Homebrew");

            var aftermarketEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(nesPlatform, "Micro Mages (World) (Aftermarket)", 2019, "No-Intro");
            var homebrewEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(nesPlatform, "Blade Buster (World) (Homebrew)", 2010, "SmokeMonster HTGDB / SMDB");

            aftermarketEntry.Should().NotBeNull();
            aftermarketEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionAftermarketAndHomebrew);
            aftermarketEntry.RegionName.Should().Be("Aftermarket & Homebrew");
            aftermarketEntry.RevisionTag.Should().Be("Aftermarket");

            homebrewEntry.Should().NotBeNull();
            homebrewEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionAftermarketAndHomebrew);
            homebrewEntry.RegionName.Should().Be("Aftermarket & Homebrew");
            homebrewEntry.RevisionTag.Should().Be("Homebrew");
        }

        [Test]
        public void should_couple_cross_region_and_colon_separated_dlc_with_base_game_only()
        {
            var entries = new List<GameCatalogEntry>
            {
                new GameCatalogEntry
                {
                    Title = "Borderlands 2",
                    BaseTitle = "Borderlands 2",
                    NoIntroName = "Borderlands 2 (USA)",
                    RegionNumber = GameCatalogProxy.RegionUsa,
                    RegionName = "USA",
                    RevisionTag = "Retail (v1.0)"
                },
                new GameCatalogEntry
                {
                    Title = "Borderlands 2: Tiny Tina's Assault on Dragon Keep",
                    BaseTitle = "Borderlands 2: Tiny Tina's Assault on Dragon Keep",
                    NoIntroName = "Borderlands 2: Tiny Tina's Assault on Dragon Keep (World) (DLC)",
                    RegionNumber = GameCatalogProxy.RegionOtherRegions,
                    RegionName = "World",
                    RevisionTag = "DLC"
                },
                new GameCatalogEntry
                {
                    Title = "Borderlands 2",
                    BaseTitle = "Borderlands 2",
                    NoIntroName = "Borderlands 2 (World) (Update v1.1)",
                    RegionNumber = GameCatalogProxy.RegionOtherRegions,
                    RegionName = "World",
                    RevisionTag = "Update v1.1"
                },
                new GameCatalogEntry
                {
                    Title = "Orphaned Game - Expansion Pack",
                    BaseTitle = "Orphaned Game - Expansion Pack",
                    NoIntroName = "Orphaned Game - Expansion Pack (USA) (DLC)",
                    RegionNumber = GameCatalogProxy.RegionUsa,
                    RegionName = "USA",
                    RevisionTag = "DLC"
                }
            };

            GameCatalogProxy.PairDlcWithBaseGames(entries);

            entries.Should().HaveCount(3);
            entries.Should().OnlyContain(e => e.Title == "Borderlands 2" && e.RegionNumber == GameCatalogProxy.RegionUsa);
            entries.Should().Contain(e => e.RevisionTag == "DLC • Tiny Tina's Assault on Dragon Keep");
            entries.Should().Contain(e => e.RevisionTag == "Update v1.1");
        }

        [Test]
        public void should_deduplicate_overlapping_dat_hashes_and_reject_secondary_tracks()
        {
            Subject.TryGetPlatformEntryBySlug("saturn", out var saturnPlatform).Should().BeTrue();
            Subject.InvalidatePlatformCache(saturnPlatform.CatalogId);

            var redumpDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9301,
                Name = "Sega - Saturn (Redump)",
                Category = "Redump"
            };
            var smdbDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9302,
                Name = "Sega - Saturn (SMDB)",
                Category = "SmokeMonster SMDB"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9301,
                    GameName = "Nights into Dreams... (USA)",
                    RomName = "Nights into Dreams... (USA) (Track 1).bin",
                    Sha1 = "1212121212121212121212121212121212121212",
                    Crc32 = "aabbccdd"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9301,
                    GameName = "Nights into Dreams... (USA)",
                    RomName = "Nights into Dreams... (USA) (Track 2).bin",
                    Sha1 = "3434343434343434343434343434343434343434",
                    Crc32 = "eeff0011"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9302,
                    GameName = "NiGHTS into Dreams (USA)",
                    RomName = "NiGHTS into Dreams (USA).cue",
                    SmdbPath = "Sega Saturn/1 USA/NiGHTS into Dreams (USA).cue",
                    Sha1 = "1212121212121212121212121212121212121212"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { redumpDat, smdbDat });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(saturnPlatform.Slug, saturnPlatform.Name, saturnPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(saturnPlatform.CatalogId, Language.English, null);
            var nightsEpisodes = tuple.Item2.Where(e => e.Title.Contains("Nights into Dreams", System.StringComparison.OrdinalIgnoreCase)).ToList();

            nightsEpisodes.Should().ContainSingle();
        }

        [Test]
        public void should_deduplicate_nes_smdb_headered_retail_variants_and_isolate_retrobit_and_hack_updates()
        {
            Subject.TryGetPlatformEntryBySlug("nes", out var nesPlatform).Should().BeTrue();
            Subject.InvalidatePlatformCache(nesPlatform.CatalogId);

            var noIntroDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9401,
                Name = "Nintendo - Nintendo Entertainment System (No-Intro)",
                Category = "No-Intro"
            };
            var smdbDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9402,
                Name = "Nintendo - Nintendo Entertainment System (SMDB)",
                Category = "SmokeMonster SMDB"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9401,
                    GameName = "10-Yard Fight (USA, Europe)",
                    RomName = "10-Yard Fight (USA, Europe).nes",
                    Crc32 = "c986cda2"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9402,
                    GameName = "10-Yard Fight (USA, Europe)",
                    RomName = "10-Yard Fight (USA, Europe).nes",
                    SmdbPath = "EverDrive N8/1 US - A-F/10-Yard Fight (USA, Europe).nes",
                    Crc32 = "c38b62cb"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9401,
                    GameName = "1943 - The Battle of Midway (USA)",
                    RomName = "1943 - The Battle of Midway (USA).nes",
                    Crc32 = "46f660c9"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9401,
                    GameName = "1943 - The Battle of Midway (USA) (Retro-Bit Generations)",
                    RomName = "1943 - The Battle of Midway (USA) (Retro-Bit Generations).nes",
                    Crc32 = "5564b222"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9402,
                    GameName = "1943 - The Battle of Midway (USA)",
                    RomName = "1943 - The Battle of Midway (USA).nes",
                    SmdbPath = "EverDrive N8/1 US - A-F/1943 - The Battle of Midway (USA).nes",
                    Crc32 = "d131bf15"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9402,
                    GameName = "1943 - The Battle of Midway - 2011 Update (1943 Hack)",
                    RomName = "1943 - The Battle of Midway - 2011 Update (1943 Hack).nes",
                    SmdbPath = "EverDrive N8/4 Hacks/Hacks A-B/1943 - The Battle of Midway - 2011 Update (1943 Hack).nes",
                    Crc32 = "deadbeef"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { noIntroDat, smdbDat });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(nesPlatform.Slug, nesPlatform.Name, nesPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(nesPlatform.CatalogId, Language.English, null);
            var episodes = tuple.Item2;

            var yardUsa = episodes.Where(e =>
                e.RegionNumber == GameCatalogProxy.RegionUsa &&
                e.Title.Contains("10-Yard Fight", System.StringComparison.OrdinalIgnoreCase)).ToList();
            yardUsa.Should().ContainSingle();

            var battleUsa = episodes.Where(e =>
                e.RegionNumber == GameCatalogProxy.RegionUsa &&
                e.Title.Contains("1943 - The Battle of Midway", System.StringComparison.OrdinalIgnoreCase)).ToList();
            battleUsa.Should().HaveCount(2);
            battleUsa.Should().ContainSingle(e => e.Overview.Contains("Retail (v1.0)") && e.Monitored);
            battleUsa.Should().ContainSingle(e => e.Overview.Contains("Retro-Bit Generations") && !e.Monitored);
            battleUsa.Should().NotContain(e => e.Title.Contains("Hack", System.StringComparison.OrdinalIgnoreCase) || e.Title.Contains("2011 Update", System.StringComparison.OrdinalIgnoreCase));

            var battleHacks = episodes.Where(e =>
                e.RegionNumber == GameCatalogProxy.RegionRomHacks &&
                e.Title.Contains("1943", System.StringComparison.OrdinalIgnoreCase)).ToList();
            battleHacks.Should().ContainSingle();
        }

        [Test]
        public void should_never_re_region_rom_hack_with_update_in_title_during_dlc_pairing()
        {
            Subject.TryGetPlatformEntryBySlug("nes", out var nesPlatform).Should().BeTrue();

            var baseGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(nesPlatform, "1943 - The Battle of Midway (USA)", 1988, "No-Intro");
            var hackUpdate = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                nesPlatform,
                "1943 - The Battle of Midway - 2011 Update (1943 Hack)",
                1988,
                "ROM Hacks | EverDrive N8/4 Hacks/Hacks A-B/1943 - The Battle of Midway - 2011 Update (1943 Hack).nes");

            hackUpdate.Should().NotBeNull();
            hackUpdate.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);

            var list = new List<GameCatalogEntry> { baseGame, hackUpdate };
            GameCatalogProxy.PairDlcWithBaseGames(list);

            list.Should().Contain(hackUpdate);
            hackUpdate.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);
            list.Count(e => e.RegionNumber == GameCatalogProxy.RegionUsa).Should().Be(1);
        }

        [Test]
        public void should_exclude_hashless_builtin_games_when_dat_entries_exist_for_platform()
        {
            Subject.TryGetPlatformEntryBySlug("gba", out var gbaPlatform).Should().BeTrue();
            Subject.InvalidatePlatformCache(gbaPlatform.CatalogId);

            var noIntroDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9501,
                Name = "Nintendo - Game Boy Advance (No-Intro)",
                Category = "No-Intro"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9501,
                    GameName = "Metroid Fusion (USA)",
                    RomName = "Metroid Fusion (USA).gba",
                    Sha1 = "abababababababababababababababababababab",
                    Crc32 = "11223344"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { noIntroDat });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(gbaPlatform.Slug, gbaPlatform.Name, gbaPlatform.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(gbaPlatform.CatalogId, Language.English, null);

            tuple.Item2.Should().ContainSingle(e => e.Title == "Metroid Fusion");
            tuple.Item2.Should().NotContain(e => e.Title.Contains("Pokemon - Emerald Version", System.StringComparison.OrdinalIgnoreCase));
        }

        [Test]
        public void should_keep_native_rerelease_editions_as_non_primary_versions_below_official_retail()
        {
            GameCatalogProxy.IsValidGameTitle("1943 - The Battle of Midway (USA) (Retro-Bit Generations)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Legend (USA) (Pixel Heart)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Earthworm Jim (USA) (Evercade)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Dragon Spirit (USA) (Switch Online, Namco Museum Archives Vol 1)").Should().BeTrue();

            GameCatalogProxy.IsCompilationOrReReleaseVersion("Retro-Bit Generations", "1943 - The Battle of Midway (USA) (Retro-Bit Generations)").Should().BeTrue();
            GameCatalogProxy.IsCompilationOrReReleaseVersion("Evercade", "Earthworm Jim (USA) (Evercade)").Should().BeTrue();
            GameCatalogProxy.IsCompilationOrReReleaseVersion("Retail (v1.0)", "1943 - The Battle of Midway (USA)").Should().BeFalse();

            GameCatalogProxy.GetRevisionSortOrder("Evercade").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("Retail (v1.0)"));
            GameCatalogProxy.GetRevisionSortOrder("Switch Online").Should().BeLessThan(GameCatalogProxy.GetRevisionSortOrder("Retail (v1.0)"));

            GameCatalogProxy.IsValidGameTitle("Holy Diver (USA) (Retro-Bit)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Sonic Generations (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Kingdom Hearts (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Sonic Mega Collection (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Collection of Mana (USA)").Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle("Namco Museum Archives Vol 2 (USA)").Should().BeTrue();
        }

        [Test]
        public void should_follow_htgdb_region_sorting_and_pair_betas_protos_revisions_with_parent_region()
        {
            Subject.TryGetPlatformEntryBySlug("genesis", out var genesisPlatform).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("ps1", out var ps1Platform).Should().BeTrue();

            // Priority: US (including World & USA+EUR/JPN combos) -> EUR -> JPN -> Other Regions
            var worldGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Sonic The Hedgehog (World)", 1991, "No-Intro");
            var multiUsaGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Streets of Rage 2 (USA, Europe)", 1992, "No-Intro");
            var eurAusGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Alien Soldier (Europe, Australia)", 1995, "No-Intro");
            var jpnGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Pulseman (Japan)", 1994, "No-Intro");
            var brazilGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Duke Nukem 3D (Brazil)", 1998, "No-Intro");
            var koreaGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Comix Zone (Korea)", 1995, "No-Intro");
            var australiaGame = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Daze Before Christmas (Australia)", 1994, "No-Intro");

            worldGame.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            multiUsaGame.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            eurAusGame.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);
            jpnGame.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);
            brazilGame.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            koreaGame.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            australiaGame.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);

            // Betas, Prototypes, and Revisions stay in their parent ROM's geographic region
            var betaUs = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Sonic The Hedgehog (USA) (Beta)", 1991, "SmokeMonster HTGDB / SMDB | Genesis/4 Betas & Prototypes/Sonic (USA) (Beta).md");
            var protoEur = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Micro Machines (Europe) (Proto)", 1993, "SmokeMonster HTGDB / SMDB");
            var revJpn = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(genesisPlatform, "Phantasy Star IV (Japan) (Rev A)", 1993, "SmokeMonster HTGDB / SMDB | Genesis/Revisions/Phantasy Star IV (Japan) (Rev A).md");

            betaUs.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
            betaUs.RevisionTag.Should().Contain("Beta");
            protoEur.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);
            protoEur.RevisionTag.Should().Contain("Proto");
            revJpn.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);
            revJpn.RevisionTag.Should().Contain("Rev A");

            // Magazines & Books stay in RegionMagazinesAndBooks with issues folded under parent magazine title
            var opm1 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(ps1Platform, "Official PlayStation Magazine - Issue 04 (Europe)", 1996, "Redump");
            var opm2 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(ps1Platform, "Official PlayStation Magazine - Issue 05 (Europe)", 1996, "Redump");

            opm1.RegionNumber.Should().Be(GameCatalogProxy.RegionBooksMagazinesAndSamplers);
            opm2.RegionNumber.Should().Be(GameCatalogProxy.RegionBooksMagazinesAndSamplers);
            opm1.Title.Should().Be(opm2.Title);
            opm1.RevisionTag.Should().Be("Issue 04");
            opm2.RevisionTag.Should().Be("Issue 05");

            // Utilities label
            var util = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(ps1Platform, "Action Replay (USA)", 1997, "Redump");
            util.RegionNumber.Should().Be(GameCatalogProxy.RegionUtilities);
            util.RegionName.Should().Be("Utilities");
        }

        [Test]
        public void should_assign_regions_strictly_from_dat_db_without_guessing_and_fallback_to_next_db()
        {
            Subject.TryGetPlatformEntryBySlug("switch", out var switchPlatform).Should().BeTrue();

            // 1. No guessing from language tags or title substrings when DAT/DB provides no explicit region
            var titleTrap1 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "Duke Nukem Forever", 2020, "No-Intro");
            var titleTrap2 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "Super Mario World", 2020, "No-Intro");
            var titleTrap3 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "France 98", 2020, "No-Intro");
            var titleTrap4 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "Paladin's Quest", 2020, "No-Intro");
            var titleTrap5 = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "USA Basketball", 2020, "No-Intro");
            var langOnlyJa = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "Some Game (Ja)", 2020, "No-Intro");
            var langOnlyEu = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(switchPlatform, "Some Game (En,Fr,De)", 2020, "No-Intro");

            titleTrap1.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            titleTrap1.HasExplicitRegion.Should().BeFalse();
            titleTrap2.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            titleTrap3.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            titleTrap4.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            titleTrap5.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            langOnlyJa.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            langOnlyJa.HasExplicitRegion.Should().BeFalse();
            langOnlyEu.RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            langOnlyEu.HasExplicitRegion.Should().BeFalse();

            GameCatalogProxy.ResolveCatalogRegionLabel(null, "JA", "RMGJ01", "Some Game (Ja)").Should().Be("Other Regions");
            GameCatalogProxy.EnsureGeographicRegionTag("Mystery Title", "Mystery Title", null).Should().Be("Mystery Title");

            // 2. DatParserService populates DatEntry.Region from Logiqx XML <release region="..."> / <region>
            var datParser = new Controllarr.Core.Dat.DatParserService();
            var xmlDat = @"<datafile>
  <header><name>Test DAT</name><category>Redump</category></header>
  <game name=""Ico"">
    <region>EUR</region>
    <rom name=""Ico.bin"" size=""1024"" crc=""12345678"" />
  </game>
  <game name=""Mother 3"">
    <release name=""Mother 3"" region=""Japan"" />
    <rom name=""Mother 3.gba"" size=""1024"" crc=""87654321"" />
  </game>
</datafile>";
            var (_, parsedDatEntries) = datParser.Parse(xmlDat);
            parsedDatEntries.Should().HaveCount(2);
            parsedDatEntries[0].Region.Should().Be("EUR");
            parsedDatEntries[1].Region.Should().Be("Japan");

            // 3. SmdbParserService preserves full multi-region tags on DatEntry.Region
            var smdbParser = new Controllarr.Core.Dat.SmdbParserService();
            var smdbLine = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\tEverDrive/1 USA/Multi Game (Japan, USA).nes\tbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\tcccccccccccccccccccccccccccccccc\t11223344";
            using var smdbStream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(smdbLine));
            var (_, parsedSmdbEntries) = smdbParser.Parse(smdbStream, "Test SMDB");
            parsedSmdbEntries.Should().ContainSingle();
            parsedSmdbEntries[0].Region.Should().Be("Japan, USA");

            // 4. Cross-DB fallback: Switch is uncovered by HTGDB (or HTGDB entry lacks region), so fallback to Switch verification DB succeeds;
            //    when HTGDB explicitly specifies a region folder/category for a hash, HTGDB takes precedence.
            const string sharedHashFallback = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            const string sharedHashHtgdbWins = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile>
                {
                    new Controllarr.Core.Dat.DatFile { Id = 2101, Name = "SmokeMonster SMDB", Category = "SmokeMonster SMDB" },
                    new Controllarr.Core.Dat.DatFile { Id = 2102, Name = "Nintendo - Nintendo Switch (No-Intro)", Category = "No-Intro" }
                });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("switch", "Nintendo Switch", Moq.It.IsAny<string>()))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 2101,
                        GameName = "Mystery Switch Game",
                        RomName = "Mystery Switch Game.xci",
                        SmdbPath = "Misc/Mystery Switch Game.xci",
                        Sha256 = sharedHashFallback,
                        Crc32 = "aa000001"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 2102,
                        GameName = "Mystery Switch Game (Europe)",
                        RomName = "Mystery Switch Game (Europe).xci",
                        Sha256 = sharedHashFallback,
                        Crc32 = "aa000001",
                        Region = "EUR"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 2102,
                        GameName = "Priority Match Game (USA)",
                        RomName = "Priority Match Game (USA).xci",
                        Sha256 = sharedHashHtgdbWins,
                        Crc32 = "bb000002",
                        Region = "USA"
                    },
                    new Controllarr.Core.Dat.DatEntry
                    {
                        DatFileId = 2101,
                        GameName = "Priority Match Game",
                        RomName = "Priority Match Game.xci",
                        SmdbPath = "2 Japan/Priority Match Game.xci",
                        Sha256 = sharedHashHtgdbWins,
                        Crc32 = "bb000002"
                    }
                });

            Subject.InvalidatePlatformCache(1014);
            var tuple = Subject.GetSeriesInfo(1014, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "Mystery Switch Game" && e.RegionNumber == GameCatalogProxy.RegionEurope);
            tuple.Item2.Should().Contain(e => e.Title == "Priority Match Game" && e.RegionNumber == GameCatalogProxy.RegionJapan);
        }

        [Test]
        public void should_deduplicate_magazine_and_sampler_entries_with_matching_hashes()
        {
            Subject.TryGetPlatformEntryBySlug("ps1", out var ps1Platform).Should().BeTrue();

            var first = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(ps1Platform, "Famitsu Wave - 1998-09 (Japan)", 1998, "Redump");
            first.ExpectedSha1 = "1111111111111111111111111111111111111111";
            first.ExpectedCrc32 = "deadbeef";

            var duplicateSameHashDifferentTitle = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(ps1Platform, "Famitsu Wave Vol. 1 - September 1998 (Japan)", 1998, "Redump");
            duplicateSameHashDifferentTitle.ExpectedSha1 = "1111111111111111111111111111111111111111";
            duplicateSameHashDifferentTitle.ExpectedCrc32 = "deadbeef";

            var distinctIssue = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(ps1Platform, "PlayStation Underground v2.4 (USA)", 1998, "Redump");
            distinctIssue.ExpectedSha1 = "2222222222222222222222222222222222222222";
            distinctIssue.ExpectedCrc32 = "cafebabe";

            var entries = new System.Collections.Generic.List<GameCatalogEntry>
            {
                first,
                duplicateSameHashDifferentTitle,
                distinctIssue
            };

            GameCatalogProxy.DeduplicateCatalogEntriesByHash(entries);

            entries.Should().HaveCount(2);
            entries[0].RegionNumber.Should().Be(GameCatalogProxy.RegionBooksMagazinesAndSamplers);
            entries[0].RegionName.Should().Be("Miscellaneous");
            entries[1].RegionNumber.Should().Be(GameCatalogProxy.RegionBooksMagazinesAndSamplers);
            entries[1].RevisionTag.Should().Be("Issue 2.4");
        }

        [Test]
        public void should_resolve_smdb_urls_from_htgdb_instead_of_legacy_smokemonster()
        {
            const string expectedPrefix = "https://raw.githubusercontent.com/frederic-mahe/Hardware-Target-Game-Database/master/EverDrive%20Pack%20SMDBs/";

            foreach (var slug in new[] { "nes", "snes", "n64", "gb", "gbc", "gba", "genesis", "atari5200", "colecovision", "channelf", "vectrex", "dreamcast", "psx", "saturn" })
            {
                var url = GameCatalogProxy.GetHtgdbSmdbUrl(slug);
                url.Should().NotBeNullOrWhiteSpace(slug);
                url.Should().StartWith(expectedPrefix);
                url.Should().NotContain("SmokeMonsterPacks");
            }
        }

        [Test]
        public void should_filter_shared_gametdb_catalogs_by_platform_type()
        {
            var wiiTdbXml = @"<xml>
  <game name=""Super Mario Sunshine"">
    <id>GMSE01</id>
    <type>GameCube</type>
    <region>NTSC-U</region>
    <languages>EN</languages>
    <rom name=""Super Mario Sunshine (USA).iso"" size=""1459978240"" crc=""00000001"" md5=""00000000000000000000000000000001"" sha1=""0000000000000000000000000000000000000001"" />
  </game>
  <game name=""Super Mario Galaxy"">
    <id>RMGE01</id>
    <type></type>
    <region>NTSC-U</region>
    <languages>EN</languages>
    <rom name=""Super Mario Galaxy (USA).iso"" size=""4699979776"" crc=""00000002"" md5=""00000000000000000000000000000002"" sha1=""0000000000000000000000000000000000000002"" />
  </game>
  <game name=""World of Goo"">
    <id>WGEE01</id>
    <type>WiiWare</type>
    <region>NTSC-U</region>
    <languages>EN</languages>
    <rom name=""World of Goo (USA).wad"" size=""40000000"" crc=""00000003"" md5=""00000000000000000000000000000003"" sha1=""0000000000000000000000000000000000000003"" />
  </game>
</xml>";

            var gcPlatform = new PlatformCatalogEntry { Name = "Nintendo GameCube", Slug = "gamecube", ReleaseYear = 2001 };
            var wiiPlatform = new PlatformCatalogEntry { Name = "Nintendo Wii", Slug = "wii", ReleaseYear = 2006 };
            var wiiWarePlatform = new PlatformCatalogEntry { Name = "Nintendo WiiWare", Slug = "wiiware", ReleaseYear = 2008 };

            var gcResults = Subject.ParseGameTdbXmlContent(gcPlatform, wiiTdbXml, new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase));
            gcResults.Should().ContainSingle(g => g.Title == "Super Mario Sunshine");

            var wiiResults = Subject.ParseGameTdbXmlContent(wiiPlatform, wiiTdbXml, new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase));
            wiiResults.Should().ContainSingle(g => g.Title == "Super Mario Galaxy");

            var wiiWareResults = Subject.ParseGameTdbXmlContent(wiiWarePlatform, wiiTdbXml, new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase));
            wiiWareResults.Should().ContainSingle(g => g.Title == "World of Goo");

            var dsTdbXml = @"<xml>
  <game name=""Mario Kart DS"">
    <id>AMCE</id>
    <type></type>
    <region>NTSC-U</region>
    <languages>EN</languages>
    <rom name=""Mario Kart DS (USA).nds"" size=""33554432"" crc=""00000004"" md5=""00000000000000000000000000000004"" sha1=""0000000000000000000000000000000000000004"" />
  </game>
  <game name=""Shantae: Risky's Revenge"">
    <id>KSAE</id>
    <type>DSiWare</type>
    <region>NTSC-U</region>
    <languages>EN</languages>
    <rom name=""Shantae - Risky's Revenge (USA).nds"" size=""16777216"" crc=""00000005"" md5=""00000000000000000000000000000005"" sha1=""0000000000000000000000000000000000000005"" />
  </game>
</xml>";

            var ndsPlatform = new PlatformCatalogEntry { Name = "Nintendo DS", Slug = "nds", ReleaseYear = 2004 };
            var dsiWarePlatform = new PlatformCatalogEntry { Name = "Nintendo DSiWare", Slug = "dsiware", ReleaseYear = 2009 };

            var ndsResults = Subject.ParseGameTdbXmlContent(ndsPlatform, dsTdbXml, new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase));
            ndsResults.Should().ContainSingle(g => g.Title == "Mario Kart DS");

            var dsiWareResults = Subject.ParseGameTdbXmlContent(dsiWarePlatform, dsTdbXml, new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase));
            dsiWareResults.Should().ContainSingle(g => g.Title == "Shantae: Risky's Revenge");
        }

        [Test]
        public void should_parse_arduboy_community_repo_json_catalog()
        {
            GameCatalogProxy.GetIndieHandheldCatalogUrl("arduboy").Should().Be("https://arduboy.ried.cl/repo.json");
            GameCatalogProxy.GetIndieHandheldCatalogUrl("nes").Should().BeNull();

            var arduboyPlatform = new PlatformCatalogEntry { Name = "Arduboy", Slug = "arduboy", ReleaseYear = 2016 };
            const string sampleJson = @"{
  ""items"": [
    {
      ""title"": ""101 Starships"",
      ""description"": ""Destroy this huge fleet and survive."",
      ""genre"": ""Shooter"",
      ""banner"": ""https://raw.githubusercontent.com/eried/ArduboyCollection/master/Shooter/101.png"",
      ""date"": ""2017-10-31T13:25:29Z""
    },
    {
      ""title"": ""101 Starships"",
      ""description"": ""Duplicate entry should be skipped.""
    }
  ]
}";

            var results = Subject.ParseArduboyRepoJsonContent(arduboyPlatform, sampleJson, new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase));

            results.Should().ContainSingle();
            var game = results[0];
            game.Title.Should().Be("101 Starships");
            game.ReleaseYear.Should().Be(2017);
            game.Overview.Should().Be("Destroy this huge fleet and survive.");
            game.PosterUrl.Should().Be("https://raw.githubusercontent.com/eried/ArduboyCollection/master/Shooter/101.png");
            game.VerificationSource.Should().Be("Arduboy Community Repo");
        }

        [Test]
        public void should_register_phase_d_indie_handheld_and_fantasy_console_platforms()
        {
            var expectedPlatforms = new[]
            {
                ("pico8", "PICO-8", "PICO-8", ".p8"),
                ("tic80", "TIC-80", "TIC-80", ".tic"),
                ("uzebox", "Uzebox", "Uzebox", ".uze"),
                ("wasm4", "WASM-4", "WASM-4", ".wasm")
            };

            foreach (var (slug, expectedName, expectedLibretro, expectedExt) in expectedPlatforms)
            {
                Subject.TryGetPlatformEntryBySlug(slug, out var platform).Should().BeTrue(slug);
                platform.Name.Should().Be(expectedName);
                platform.LibretroSystemName.Should().Be(expectedLibretro);
                platform.Extensions.Should().Contain(expectedExt);
                Controllarr.Core.MediaFiles.MediaFileExtensions.RomExtensions.Should().Contain(expectedExt);
            }
        }

        [Test]
        public void should_parse_clrmamepro_dat_with_quoted_hashes_for_tic80()
        {
            const string tic80Dat = @"clrmamepro (
	name ""TIC-80""
	description ""TIC-80""
	version ""2026.11.01""
)

game (
	name ""'Dress up for Love'""
	description ""'Dress Up For Love'""
	rom ( name ""'Dress up for Love'.tic"" size ""40908"" md5 ""e573ded787e6367d337c3755982de4f9"" crc ""806e2dc4"" )
)
";
            Subject.TryGetPlatformEntryBySlug("tic80", out var tic80).Should().BeTrue();
            tic80.LibretroSystemName.Should().Be("TIC-80");

            var datParser = new Controllarr.Core.Dat.DatParserService();
            var (_, entries) = datParser.Parse(tic80Dat);
            entries.Should().ContainSingle();
            entries[0].GameName.Should().Be("'Dress up for Love'");
            entries[0].Crc32.Should().Be("806e2dc4");
            entries[0].Md5.Should().Be("e573ded787e6367d337c3755982de4f9");
            entries[0].Size.Should().Be(40908);
        }

        [Test]
        public void should_strip_tilde_flanked_tags_from_catalog_titles_while_preserving_classification()
        {
            Subject.TryGetPlatformEntryBySlug("segacd", out var segacdPlatform).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("snes", out var snesPlatform).Should().BeTrue();

            var homebrew = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(segacdPlatform, "~Homebrew~ Mighty Mighty Missile!", 2021, "Redump");
            homebrew.Should().NotBeNull();
            homebrew.Title.Should().Be("Mighty Mighty Missile!");
            homebrew.BaseTitle.Should().Be("Mighty Mighty Missile!");
            homebrew.RegionNumber.Should().Be(GameCatalogProxy.RegionAftermarketAndHomebrew);

            var hack = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(snesPlatform, "Super Mario World ~Hack~", 2015, "ROM Hacks");
            hack.Should().NotBeNull();
            hack.Title.Should().Be("Super Mario World");
            hack.RegionNumber.Should().Be(GameCatalogProxy.RegionRomHacks);

            var proto = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(snesPlatform, "~Prototype~ Sonic X-treme (USA)", 1996, "No-Intro");
            proto.Should().NotBeNull();
            proto.Title.Should().Be("Sonic X-treme");
            proto.IsLatestRevision.Should().BeFalse();
        }

        [Test]
        public void should_enforce_no_arcade_allowlist_and_parse_mame_software_list_xml()
        {
            GameCatalogProxy.GetMameSoftwareListUrl("satellaview").Should().Be("https://raw.githubusercontent.com/mamedev/mame/master/hash/snes_bspack.xml");
            GameCatalogProxy.GetMameSoftwareListUrl("sufamiturbo").Should().Be("https://raw.githubusercontent.com/mamedev/mame/master/hash/snes_strom.xml");
            GameCatalogProxy.GetMameSoftwareListUrl("neogeo").Should().Be("https://raw.githubusercontent.com/mamedev/mame/master/hash/neogeo.xml");
            GameCatalogProxy.GetMameSoftwareListUrl("gamecom").Should().Be("https://raw.githubusercontent.com/mamedev/mame/master/hash/gamecom.xml");
            GameCatalogProxy.GetMameSoftwareListUrl("gameandwatch").Should().BeNull();
            GameCatalogProxy.GetMameSoftwareListUrl("mame").Should().BeNull();
            GameCatalogProxy.GetMameSoftwareListUrl("cps1").Should().BeNull();

            Subject.TryGetPlatformEntryBySlug("satellaview", out var platform).Should().BeTrue();

            var xml = @"<?xml version=""1.0""?>
<softwarelist name=""satellaview"" description=""Nintendo Satellaview"">
  <software name=""bszelda"">
    <description>BS Zelda no Densetsu (Japan)</description>
    <year>1995</year>
    <part name=""cart"" interface=""bs_cart"">
      <dataarea name=""rom"" size=""1048576"">
        <rom name=""bszelda.bs"" size=""1048576"" crc=""a1b2c3d4"" sha1=""0123456789abcdef0123456789abcdef01234567""/>
      </dataarea>
    </part>
  </software>
</softwarelist>";

            var results = Subject.ParseMameSoftwareListXmlContent(platform, xml, new HashSet<string>(), false, new HashSet<string>());
            results.Should().ContainSingle();
            results[0].Title.Should().Be("BS Zelda no Densetsu");
            results[0].ReleaseYear.Should().Be(1995);
            results[0].ExpectedCrc32.Should().Be("a1b2c3d4");
            results[0].ExpectedSha1.Should().Be("0123456789abcdef0123456789abcdef01234567");
        }

        [Test]
        public void should_parse_nopaystation_catalog()
        {
            GameCatalogProxy.GetNoPayStationTsvUrl("psvita").Should().Be("https://nopaystation.com/tsv/PSV_GAMES.tsv");

            Subject.TryGetPlatformEntryBySlug("psvita", out var vitaPlatform).Should().BeTrue();
            var tsv = "Title ID\tRegion\tName\tPKG direct link\tRAP\tContent ID\tLast Modification Date\tDownload .RAP file\tFile Size\tSHA256\n" +
                      "PCSE00001\tUS\tUncharted: Golden Abyss\thttp://example.com/a.pkg\t\tUP9000-PCSE00001_00-0000000000000000\t2020-01-01\t\t3221225472\t0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\n";
            var npsResults = Subject.ParseNoPayStationTsvContent(vitaPlatform, tsv, new HashSet<string>());
            npsResults.Should().ContainSingle();
            npsResults[0].Title.Should().Be("Uncharted: Golden Abyss");
            npsResults[0].RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);
        }

        [Test]
        public void should_merge_identical_v1_retail_across_dats_when_only_language_tag_differs()
        {
            var tosecEntry = new GameCatalogEntry
            {
                RegionNumber = GameCatalogProxy.RegionUsa,
                RevisionTag = "Retail (v1.0)",
                VerificationSource = "TOSEC",
                NoIntroName = "Blue Lightning (USA)"
            };

            var redumpEntry = new GameCatalogEntry
            {
                RegionNumber = GameCatalogProxy.RegionUsa,
                RevisionTag = "Retail (v1.0)",
                VerificationSource = "Redump",
                NoIntroName = "Blue Lightning (USA) (En,Fr,De)"
            };

            GameCatalogProxy.ShouldMergeIdenticalRetailHeaderVariant(tosecEntry, redumpEntry).Should().BeTrue();
            GameCatalogProxy.ShouldMergeIdenticalRetailHeaderVariant(redumpEntry, tosecEntry).Should().BeTrue();
        }

        [Test]
        public void should_not_merge_distinct_rerelease_variant_like_songbird()
        {
            var originalEntry = new GameCatalogEntry
            {
                RegionNumber = GameCatalogProxy.RegionUsa,
                RevisionTag = "Retail (v1.0)",
                VerificationSource = "Redump",
                NoIntroName = "Battle Morph (USA)"
            };

            var songbirdEntry = new GameCatalogEntry
            {
                RegionNumber = GameCatalogProxy.RegionUsa,
                RevisionTag = "Retail (v1.0)",
                VerificationSource = "TOSEC",
                NoIntroName = "Battle Morph (USA) (Songbird)"
            };

            GameCatalogProxy.ShouldMergeIdenticalRetailHeaderVariant(originalEntry, songbirdEntry).Should().BeFalse();
            GameCatalogProxy.ShouldMergeIdenticalRetailHeaderVariant(songbirdEntry, originalEntry).Should().BeFalse();
        }

        [Test]
        public void should_not_merge_distinct_explicit_language_editions()
        {
            var enFrDeEntry = new GameCatalogEntry
            {
                RegionNumber = GameCatalogProxy.RegionEurope,
                RevisionTag = "Retail (v1.0)",
                VerificationSource = "Redump",
                NoIntroName = "Sample Game (Europe) (En,Fr,De)"
            };

            var esItEntry = new GameCatalogEntry
            {
                RegionNumber = GameCatalogProxy.RegionEurope,
                RevisionTag = "Retail (v1.0)",
                VerificationSource = "TOSEC",
                NoIntroName = "Sample Game (Europe) (Es,It)"
            };

            GameCatalogProxy.ShouldMergeIdenticalRetailHeaderVariant(enFrDeEntry, esItEntry).Should().BeFalse();
            GameCatalogProxy.ShouldMergeIdenticalRetailHeaderVariant(esItEntry, enFrDeEntry).Should().BeFalse();
        }

        [Test]
        public void every_catalog_platform_should_resolve_at_least_one_dat_or_catalog_source()
        {
            var customCatalogSlugs = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
            {
                "switch",
                "switcheshop",
                "arduboy",
                "pico8",
                "tic80",
                "uzebox",
                "wasm4"
            };

            foreach (var slug in Controllarr.Core.Games.PlatformCatalogService.KnownPlatformSlugs)
            {
                var platformName = Controllarr.Core.Games.PlatformCatalogService.CanonicalPlatformNames.GetValueOrDefault(slug, slug);
                var info = GameCatalogProxy.GetPlatformVerificationInfo(0, slug, platformName);
                var hasDatFeed = info?.Databases != null && info.Databases.Count > 0;
                var hasMame = !string.IsNullOrWhiteSpace(GameCatalogProxy.GetMameSoftwareListUrl(slug));
                var hasHtgdb = !string.IsNullOrWhiteSpace(GameCatalogProxy.GetHtgdbSmdbUrl(slug));
                var isCustomCatalog = customCatalogSlugs.Contains(slug);

                (hasDatFeed || hasMame || hasHtgdb || isCustomCatalog)
                    .Should()
                    .BeTrue($"platform '{platformName}' ({slug}) should resolve at least one DAT or catalog verification source");
            }
        }

        [TestCase("BS Zelda no Densetsu (Japan)", null, "BS Zelda no Densetsu (Japan).bs", true)]
        [TestCase("BS F-Zero Grand Prix 2 (Japan)", null, "BS F-Zero Grand Prix 2 (Japan).sfc", true)]
        [TestCase("BS Nintendo HP - 10-18 Gou (Japan)", null, "BS Nintendo HP - 10-18 Gou (Japan).sfc", true)]
        [TestCase("Digital Magazine Busters BS - 5-10 Gou (Japan)", null, "Digital Magazine Busters BS - 5-10 Gou (Japan).sfc", true)]
        [TestCase("BS St. Giga PG - 10 Gatsugou (Japan)", null, "BS St. Giga PG - 10 Gatsugou (Japan).sfc", true)]
        [TestCase("Dai-1-Kai BS Satellaview SateSupo (Japan)", null, "Dai-1-Kai BS Satellaview SateSupo (Japan).sfc", true)]
        [TestCase("BS Radical Dreamers (T-Eng)", null, "BS Radical Dreamers [T-Eng].sfc", true)]
        [TestCase("Super Mario World (USA)", null, "Super Mario World (USA).sfc", false)]
        [TestCase("ActRaiser (USA)", null, "ActRaiser (USA).sfc", false)]
        [TestCase("F-Zero (USA)", null, "F-Zero (USA).sfc", false)]
        [TestCase("Chrono Trigger (USA)", null, "Chrono Trigger (USA).sfc", false)]
        public void should_identify_satellaview_bs_entries(string rawName, string title, string romName, bool expected)
        {
            GameCatalogProxy.IsSatellaviewEntry(rawName, title, romName).Should().Be(expected);
        }

        [Test]
        public void should_exclude_bs_entries_from_snes_and_route_them_to_satellaview()
        {
            var snesDatFile = new Controllarr.Core.Dat.DatFile
            {
                Id = 9001,
                Name = "Nintendo - Super Nintendo Entertainment System",
                Category = "No-Intro"
            };

            var snesEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = snesDatFile.Id,
                    GameName = "Super Mario World (USA)",
                    RomName = "Super Mario World (USA).sfc",
                    Sha1 = "1111111111111111111111111111111111111111",
                    Crc32 = "11111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = snesDatFile.Id,
                    GameName = "BS Zelda no Densetsu (Japan)",
                    RomName = "BS Zelda no Densetsu (Japan).sfc",
                    Sha1 = "2222222222222222222222222222222222222222",
                    Crc32 = "22222222"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                  .Setup(s => s.GetAllDatFiles())
                  .Returns(new List<Controllarr.Core.Dat.DatFile> { snesDatFile });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                  .Setup(s => s.GetEntriesForPlatform("snes", Moq.It.IsAny<string>(), Moq.It.IsAny<string>()))
                  .Returns(snesEntries);

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                  .Setup(s => s.GetEntriesForPlatform("satellaview", Moq.It.IsAny<string>(), Moq.It.IsAny<string>()))
                  .Returns(new List<Controllarr.Core.Dat.DatEntry>());

            Subject.TryGetPlatformEntryBySlug("snes", out var snesPlatform).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("satellaview", out var satPlatform).Should().BeTrue();

            var snesResult = Subject.GetSeriesInfo(snesPlatform.CatalogId, Controllarr.Core.Languages.Language.English, null);
            var satResult = Subject.GetSeriesInfo(satPlatform.CatalogId, Controllarr.Core.Languages.Language.English, null);

            snesResult.Item2.Should().Contain(g => g.Title == "Super Mario World");
            snesResult.Item2.Should().NotContain(g => g.Title.Contains("BS Zelda"));
            satResult.Item2.Should().Contain(g => g.Title.Contains("BS Zelda"));
        }

        [TestCase("snes", "SD2SNES/3 BS-X Satellaview & Sufami Turbo/Poi Poi Ninja World (Japan).st", "Poi Poi Ninja World (Japan).st", true)]
        [TestCase("snes", "SD2SNES/3 BS-X Satellaview & Sufami Turbo/BS Zelda (Japan).bs", "BS Zelda (Japan).bs", true)]
        [TestCase("snes", "SD2SNES/1 US - A-Z/Super Mario World (USA).sfc", "Super Mario World (USA).sfc", false)]
        [TestCase("nes", "EverDrive N8/3 Famicom Disk System/Zelda no Densetsu (Japan).fds", "Zelda no Densetsu (Japan).fds", true)]
        [TestCase("nes", "EverDrive N8/1 US - A-Z/Super Mario Bros. (USA).nes", "Super Mario Bros. (USA).nes", false)]
        [TestCase("n64", "EverDrive 64/3 64DD Disk Drive/F-Zero X Expansion Kit (Japan).ndd", "F-Zero X Expansion Kit (Japan).ndd", true)]
        [TestCase("n64", "EverDrive 64/1 US - A-Z/Super Mario 64 (USA).z64", "Super Mario 64 (USA).z64", false)]
        [TestCase("genesis", "Mega EverDrive/3 Sega 32X/Knuckles' Chaotix (USA).32x", "Knuckles' Chaotix (USA).32x", true)]
        [TestCase("genesis", "Mega EverDrive/1 US - A-F/Aladdin (USA).md", "Aladdin (USA).md", false)]
        [TestCase("sms", "Master EverDrive/3 Sega SG-1000/Flicky (Japan).sg", "Flicky (Japan).sg", true)]
        [TestCase("sms", "Master EverDrive/3 Game Gear Conversions/Sonic Chaos.gg", "Sonic Chaos.gg", true)]
        [TestCase("sms", "Master EverDrive/1 US - A-Z/Alex Kidd in Miracle World (USA).sms", "Alex Kidd in Miracle World (USA).sms", false)]
        [TestCase("tg16", "Turbo EverDrive/3 SuperGrafx/1941 - Counter Attack (Japan).sgx", "1941 - Counter Attack (Japan).sgx", true)]
        [TestCase("tg16", "Turbo EverDrive/4 Hacks/Axelay Demo SGX Chris Covell.pce", "Axelay Demo SGX Chris Covell.pce", true)]
        [TestCase("tg16", "Turbo EverDrive/1 TurboGrafx-16 - A-Z/Bonk's Adventure (USA).pce", "Bonk's Adventure (USA).pce", false)]
        [TestCase("gba", "EverDrive GBA/3 Nintendo Game Boy & Game Boy Color/Tetris (World).gb", "Tetris (World).gb", true)]
        [TestCase("gba", "EverDrive GBA/1 USA - A-C/Advance Wars (USA).gba", "Advance Wars (USA).gba", false)]
        [TestCase("gb", "Game Boy/3 GBC Only/Shantae (USA).gbc", "Shantae (USA).gbc", true)]
        [TestCase("gb", "Game Boy/1 US - A-Z/Tetris (World).gb", "Tetris (World).gb", false)]
        [TestCase("gbc", "Game Boy Color/3 GB with GBC Color Palettes/Super Mario Land (World).gb", "Super Mario Land (World).gb", true)]
        [TestCase("gbc", "Game Boy Color/1 GBC US - A-L/Legend of Zelda, The - Link's Awakening DX (USA).gbc", "Legend of Zelda, The - Link's Awakening DX (USA).gbc", false)]
        [TestCase("ngpc", "NGPC RetroHQ/3 NGP - A-Z/King of Fighters R-1 (Japan).ngp", "King of Fighters R-1 (Japan).ngp", true)]
        [TestCase("ngpc", "NGPC RetroHQ/1 NGPC US - A-Z/SNK vs. Capcom - The Match of the Millennium (USA).ngc", "SNK vs. Capcom - The Match of the Millennium (USA).ngc", false)]
        [TestCase("wonderswan", "WonderSwan/1 WonderSwan A-Z/Gunpey (Japan).ws", "Gunpey (Japan).ws", true)]
        [TestCase("wonderswan", "WonderSwan/1 WonderSwan Color A-Z/Final Fantasy (Japan).wsc", "Final Fantasy (Japan).wsc", false)]
        [TestCase("segacd", "Sega CD/3 Sega CD 32X/Corpse Killer (USA) (Sega CD 32X).chd", "Corpse Killer (USA) (Sega CD 32X).chd", false)]
        public void should_filter_addon_and_sibling_smdb_paths_while_preserving_segacd_32x(string slug, string smdbPath, string romName, bool expectedSkip)
        {
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform(slug, smdbPath, romName).Should().Be(expectedSkip);
        }

        [Test]
        public void should_not_include_dsi_dat_in_nds_feeds()
        {
            Subject.TryGetPlatformEntryBySlug("nds", out var ndsPlatform).Should().BeTrue();
            var feeds = GameCatalogProxy.BuildDatFeedsForPlatform(ndsPlatform, "Nintendo%20-%20Nintendo%20DS", Controllarr.Core.Games.EncryptionPreference.Both);
            feeds.Should().NotContain(f => f.Url.Contains("Nintendo%20DSi.dat"));
        }

        [TestCase("1941 - Counter Attack (Japan) (SGX)", null, "1941 - Counter Attack.sgx", true)]
        [TestCase("Axelay Demo SGX Chris Covell", null, "Axelay Demo SGX Chris Covell.pce", true)]
        [TestCase("Meet the SuperGrafx Demo", null, "Meet the SuperGrafx Demo.pce", true)]
        [TestCase("Bonk's Adventure (USA)", null, "Bonk's Adventure (USA).pce", false)]
        public void should_identify_supergrafx_entries(string rawName, string title, string romName, bool expected)
        {
            GameCatalogProxy.IsSuperGrafxEntry(rawName, title, romName).Should().Be(expected);
        }

        [TestCase("SuFami Turbo (Japan)", null, "SuFami Turbo (Japan).sfc", true)]
        [TestCase("Poi Poi Ninja World (Japan)", null, "Poi Poi Ninja World (Japan).st", true)]
        [TestCase("Super Mario World (USA)", null, "Super Mario World (USA).sfc", false)]
        public void should_identify_sufami_turbo_entries(string rawName, string title, string romName, bool expected)
        {
            GameCatalogProxy.IsSufamiTurboEntry(rawName, title, romName).Should().Be(expected);
        }

        [TestCase("snes", "SD2SNES/4 SPC/Chrono Trigger (USA)/01 Presentiment.spc", "01 Presentiment.spc", true)]
        [TestCase("nes", "EverDrive N8/3 NSF Music for N8 Pro & PowerPak/Mega Man 2.nsf", "Mega Man 2.nsf", true)]
        [TestCase("genesis", "Mega EverDrive/4 VGM Music Players/Mega Man Game Gear - VGM Player v3.10.bin", "Mega Man Game Gear - VGM Player v3.10.bin", true)]
        [TestCase("tg16", "Turbo EverDrive/4 Music Players/Aldynes.hes", "Aldynes.hes", true)]
        [TestCase("gba", "EverDrive GBA/2 Virtual Console/Metroid Zero Mission (USA).gba", "Metroid Zero Mission (USA).gba", true)]
        [TestCase("satellaview", "SD2SNES/3 BS-X Satellaview & Sufami Turbo/BS Zelda (Japan).bs", "BS Zelda (Japan).bs", false)]
        [TestCase("satellaview", "SD2SNES/1 US - A-E/Chrono Trigger (USA).sfc", "Chrono Trigger (USA).sfc", true)]
        [TestCase("sufamiturbo", "SD2SNES/3 BS-X Satellaview & Sufami Turbo/Poi Poi Ninja World (Japan).st", "Poi Poi Ninja World (Japan).st", false)]
        [TestCase("sufamiturbo", "SD2SNES/1 US - A-E/Chrono Trigger (USA).sfc", "Chrono Trigger (USA).sfc", true)]
        [TestCase("64dd", "EverDrive 64/3 64DD Disk Drive/F-Zero X Expansion Kit (Japan).ndd", "F-Zero X Expansion Kit (Japan).ndd", false)]
        [TestCase("64dd", "EverDrive 64/1 US - A-M/Mario Kart 64 (USA).z64", "Mario Kart 64 (USA).z64", true)]
        [TestCase("supergrafx", "Turbo EverDrive/3 SuperGrafx/1941 - Counter Attack (Japan).sgx", "1941 - Counter Attack (Japan).sgx", false)]
        [TestCase("supergrafx", "Turbo EverDrive/1 TurboGrafx-16 - A-Z/Bonk's Adventure (USA).pce", "Bonk's Adventure (USA).pce", true)]
        [TestCase("ngp", "NGPC RetroHQ/3 NGP - A-Z/King of Fighters R-1 (Japan).ngp", "King of Fighters R-1 (Japan).ngp", false)]
        [TestCase("ngp", "NGPC RetroHQ/1 NGPC US - A-Z/Metal Slug - 1st Mission (USA).ngc", "Metal Slug - 1st Mission (USA).ngc", true)]
        [TestCase("ws", "WonderSwan/1 WonderSwan A-Z/Gunpey (Japan).ws", "Gunpey (Japan).ws", false)]
        [TestCase("ws", "WonderSwan/1 WonderSwan Color A-Z/Final Fantasy (Japan).wsc", "Final Fantasy (Japan).wsc", true)]
        [TestCase("ws", "WonderSwan/1 WonderSwan A-Z/Final Fantasy (Japan).wsc", "Final Fantasy (Japan).wsc", true)]
        [TestCase("wonderswan", "WonderSwan/1 WonderSwan A-Z/Final Fantasy (Japan).wsc", "Final Fantasy (Japan).wsc", false)]
        [TestCase("ws", "WonderSwan/1 WonderSwan Color A-Z/Gunpey (Japan).ws", "Gunpey (Japan).ws", false)]
        public void should_scope_addon_platforms_to_tier3_and_exclude_audio_packs(string slug, string smdbPath, string romName, bool expectedSkip)
        {
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform(slug, smdbPath, romName).Should().Be(expectedSkip);
        }

        [Test]
        public void should_keep_dedicated_game_demos_out_of_region_8_and_group_with_retail()
        {
            Subject.TryGetPlatformEntryBySlug("segacd", out var segacd).Should().BeTrue();
            var demoEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                segacd,
                "Battlecorps (Europe) (Demo)",
                1994,
                "SmokeMonster HTGDB / SMDB | Sega CD/4 Betas, Demos, Prototypes, Revisions, etc/Demos, Samples, Sampler/Battlecorps (Europe) (Demo).chd");
            demoEntry.Should().NotBeNull();
            demoEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);

            Subject.TryGetPlatformEntryBySlug("dreamcast", out var dreamcast).Should().BeTrue();
            var magEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                dreamcast,
                "Official Sega Dreamcast Magazine Vol. 10 - January 2001 (USA)",
                2001,
                "Redump");
            magEntry.Should().NotBeNull();
            magEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionBooksMagazinesAndSamplers);
        }

        [Test]
        public void should_split_wii_virtual_console_from_wiiware_and_wii()
        {
            Subject.TryGetPlatformEntryBySlug("wiivc", out var wiivc).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("wiiware", out var wiiware).Should().BeTrue();
            wiivc.Name.Should().Be("Nintendo Wii Virtual Console");

            var xml = @"<xml>
  <game name=""Super Mario 64 (USA)""><id>NAAE</id><type>VC-N64</type><region>USA</region><locale lang=""EN""><title>Super Mario 64</title></locale><rom crc=""DD110001"" name=""Super Mario 64.wad"" size=""1000"" /></game>
  <game name=""Cave Story (USA)""><id>WCVE</id><type>WiiWare</type><region>USA</region><locale lang=""EN""><title>Cave Story</title></locale><rom crc=""DD110002"" name=""Cave Story.wad"" size=""1000"" /></game>
</xml>";

            var vcGames = Subject.ParseGameTdbXmlContent(wiivc, xml, new HashSet<string>());
            vcGames.Should().ContainSingle(g => g.Title == "Super Mario 64");
            vcGames.Should().NotContain(g => g.Title == "Cave Story");

            var wiiwareGames = Subject.ParseGameTdbXmlContent(wiiware, xml, new HashSet<string>());
            wiiwareGames.Should().ContainSingle(g => g.Title == "Cave Story");
            wiiwareGames.Should().NotContain(g => g.Title == "Super Mario 64");

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Super Mario 64 (USA) (N64) (Virtual Console).wad", "wiivc", "Nintendo Wii Virtual Console").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Super Mario 64 (USA) (N64) (Virtual Console).wad", "wiiware", "Nintendo WiiWare").Should().BeFalse();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Super Mario 64 (USA) (N64) (Virtual Console).wad", "wii", "Nintendo Wii").Should().BeFalse();
        }

        [Test]
        public void should_split_wiiu_and_3ds_virtual_console_from_eshop_and_retail()
        {
            Subject.TryGetPlatformEntryBySlug("wiiuvc", out var wiiuvc).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("wiiueshop", out var wiiueshop).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("wiiu", out var wiiu).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("3dsvc", out var threeDsvc).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("3dseshop", out var threeDseshop).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("3ds", out var threeDs).Should().BeTrue();

            var wiiuXml = @"<xml>
  <game name=""Advance Wars (USA)""><id>PAAE</id><type>VC-GBA</type><region>USA</region><locale lang=""EN""><title>Advance Wars</title></locale><rom crc=""EE110001"" name=""Advance Wars.wua"" size=""1000"" /></game>
  <game name=""Fast Racing NEO (USA)""><id>AFRE</id><type>eShop</type><region>USA</region><locale lang=""EN""><title>Fast Racing NEO</title></locale><rom crc=""EE110002"" name=""Fast Racing NEO.wua"" size=""1000"" /></game>
  <game name=""Mario Kart 8 (USA)""><id>AMKE</id><type>WiiU</type><region>USA</region><locale lang=""EN""><title>Mario Kart 8</title></locale><rom crc=""EE110003"" name=""Mario Kart 8.wud"" size=""1000"" /></game>
</xml>";

            var wiiuVcGames = Subject.ParseGameTdbXmlContent(wiiuvc, wiiuXml, new HashSet<string>());
            wiiuVcGames.Should().ContainSingle(g => g.Title == "Advance Wars");
            wiiuVcGames.Should().NotContain(g => g.Title == "Fast Racing NEO" || g.Title == "Mario Kart 8");

            var wiiuEshopGames = Subject.ParseGameTdbXmlContent(wiiueshop, wiiuXml, new HashSet<string>());
            wiiuEshopGames.Should().ContainSingle(g => g.Title == "Fast Racing NEO");
            wiiuEshopGames.Should().NotContain(g => g.Title == "Advance Wars");

            var wiiuRetailGames = Subject.ParseGameTdbXmlContent(wiiu, wiiuXml, new HashSet<string>());
            wiiuRetailGames.Should().ContainSingle(g => g.Title == "Mario Kart 8");
            wiiuRetailGames.Should().NotContain(g => g.Title == "Advance Wars");

            var threeDsXml = @"<xml>
  <game name=""Balloon Fight (USA)""><id>RAEE</id><type>VC-NES</type><region>USA</region><locale lang=""EN""><title>Balloon Fight</title></locale><rom crc=""FF110001"" name=""Balloon Fight.cia"" size=""1000"" /></game>
  <game name=""Pushmo (USA)""><id>JACE</id><type>eShop</type><region>USA</region><locale lang=""EN""><title>Pushmo</title></locale><rom crc=""FF110002"" name=""Pushmo.cia"" size=""1000"" /></game>
</xml>";

            var threeDsVcGames = Subject.ParseGameTdbXmlContent(threeDsvc, threeDsXml, new HashSet<string>());
            threeDsVcGames.Should().ContainSingle(g => g.Title == "Balloon Fight");
            threeDsVcGames.Should().NotContain(g => g.Title == "Pushmo");

            var threeDsEshopGames = Subject.ParseGameTdbXmlContent(threeDseshop, threeDsXml, new HashSet<string>());
            threeDsEshopGames.Should().ContainSingle(g => g.Title == "Pushmo");
            threeDsEshopGames.Should().NotContain(g => g.Title == "Balloon Fight");

            var threeDsRetailGames = Subject.ParseGameTdbXmlContent(threeDs, threeDsXml, new HashSet<string>());
            threeDsRetailGames.Should().NotContain(g => g.Title == "Balloon Fight");

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Nintendo Wii U Virtual Console - Advance Wars (USA) (GBA) (Virtual Console).wua", "wiiuvc", "Nintendo Wii U Virtual Console").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Nintendo Wii U Virtual Console - Advance Wars (USA) (GBA) (Virtual Console).wua", "wiiueshop", "Nintendo Wii U eShop").Should().BeFalse();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Nintendo 3DS Virtual Console - Balloon Fight (USA) (NES) (Virtual Console).cia", "3dsvc", "Nintendo 3DS Virtual Console").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsCompatible("Nintendo 3DS Virtual Console - Balloon Fight (USA) (NES) (Virtual Console).cia", "3dseshop", "Nintendo 3DS eShop").Should().BeFalse();
        }

        [Test]
        public void should_wire_gx4000_mame_software_list_and_parse_commercial_rom_hashes()
        {
            GameCatalogProxy.GetMameSoftwareListUrl("gx4000")
                .Should().Be("https://raw.githubusercontent.com/mamedev/mame/master/hash/gx4000.xml");

            Subject.TryGetPlatformEntry(1031, out var gx4000).Should().BeTrue();
            var gx4000Xml = @"<softwarelist name=""gx4000"" description=""Amstrad GX4000 cartridges"">
  <software name=""pang"">
    <description>Pang</description>
    <year>1990</year>
    <publisher>Ocean Software</publisher>
    <part name=""cart"" interface=""gx4000_cart"">
      <dataarea name=""rom"" size=""131072"">
        <rom name=""pang.bin"" size=""131072"" crc=""b6a33a07"" sha1=""128094fa2999d61466761232b25215e594ad509a""/>
      </dataarea>
    </part>
  </software>
</softwarelist>";

            var parsed = Subject.ParseMameSoftwareListXmlContent(gx4000, gx4000Xml, new HashSet<string>());

            parsed.Should().ContainSingle(g => g.Title == "Pang" && g.ReleaseYear == 1990);
            var pang = parsed.Single();
            pang.ExpectedCrc32.Should().Be("b6a33a07");
            pang.ExpectedSha1.Should().Be("128094fa2999d61466761232b25215e594ad509a");
        }

        [Test]
        public void should_ingest_supplemental_tosec_and_mame_entries_without_duplicating_primary_titles()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntryBySlug("atari2600", out var atariPlatform).Should().BeTrue();
            GameCatalogProxy.GetMameSoftwareListUrl("atari2600")
                .Should().Be("https://raw.githubusercontent.com/mamedev/mame/master/hash/a2600.xml");

            const string noIntroDat = @"clrmamepro (
	name ""Atari - 2600""
)
game (
	name ""Adventure (USA)""
	rom ( name ""Adventure (USA).a26"" size 4096 crc 11111111 )
)";

            const string tosecDat = @"clrmamepro (
	name ""Atari - 2600""
)
game (
	name ""Adventure (USA)""
	rom ( name ""Adventure (USA).a26"" size 4096 crc 22222222 )
)
game (
	name ""Supplemental Archive Exclusive (USA)""
	rom ( name ""Supplemental Archive Exclusive (USA).a26"" size 4096 crc 33333333 )
)";

            const string mameXml = @"<softwarelist name=""a2600"" description=""Atari 2600 cartridges"">
  <software name=""adventur"">
    <description>Adventure (USA)</description>
    <year>1980</year>
    <part name=""cart"" interface=""a2600_cart"">
      <dataarea name=""rom"" size=""4096"">
        <rom name=""adventure.bin"" size=""4096"" crc=""44444444"" sha1=""4444444444444444444444444444444444444444""/>
      </dataarea>
    </part>
  </software>
  <software name=""mameonly"">
    <description>MAME Only Exclusive (USA)</description>
    <year>1983</year>
    <part name=""cart"" interface=""a2600_cart"">
      <dataarea name=""rom"" size=""4096"">
        <rom name=""mameonly.bin"" size=""4096"" crc=""55555555"" sha1=""5555555555555555555555555555555555555555""/>
      </dataarea>
    </part>
  </software>
</softwarelist>";

            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .Setup(c => c.Execute(Moq.It.IsAny<Controllarr.Common.Http.HttpRequest>()))
                .Returns((Controllarr.Common.Http.HttpRequest req) =>
                {
                    var uri = req.Url.ToString();
                    if (uri.Contains("/metadat/no-intro/", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), noIntroDat);
                    }

                    if (uri.Contains("/metadat/tosec/", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), tosecDat);
                    }

                    if (uri.Contains("/hash/a2600.xml", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), mameXml);
                    }

                    return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), string.Empty, System.Net.HttpStatusCode.NotFound);
                });

            var tuple = Subject.GetSeriesInfo(atariPlatform.CatalogId, Language.English, null);

            tuple.Item2.Should().ContainSingle(e => e.Title == "Adventure" && e.RegionNumber == GameCatalogProxy.RegionUsa);
            tuple.Item2.Should().ContainSingle(e => e.Title == "Supplemental Archive Exclusive" && e.RegionNumber == GameCatalogProxy.RegionUsa);
            tuple.Item2.Should().ContainSingle(e => e.Title == "MAME Only Exclusive" && e.RegionNumber == GameCatalogProxy.RegionUsa);
        }

        [Test]
        public void should_resolve_official_redump_urls_for_public_optical_platforms_and_exclude_wiiu()
        {
            GameCatalogProxy.GetRedumpOfficialDatUrl("ps1").Should().Be("http://redump.org/datfile/psx/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("saturn").Should().Be("http://redump.org/datfile/ss/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("tgcd").Should().Be("http://redump.org/datfile/pce/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("segacd").Should().Be("http://redump.org/datfile/mcd/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("3do").Should().Be("http://redump.org/datfile/3do/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("dreamcast").Should().Be("http://redump.org/datfile/dc/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("gamecube").Should().Be("http://redump.org/datfile/gc/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("wii").Should().Be("http://redump.org/datfile/wii/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("xbox").Should().Be("http://redump.org/datfile/xbox/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("xbox360").Should().Be("http://redump.org/datfile/xbox360/");
            GameCatalogProxy.GetRedumpOfficialDatUrl("wiiu").Should().BeNull();
            GameCatalogProxy.GetRedumpOfficialDatUrl("nes").Should().BeNull();
        }

        [Test]
        public void should_parse_official_redump_xml_including_demos_betas_and_prefer_platform_data_track()
        {
            Subject.TryGetPlatformEntryBySlug("tgcd", out var tgcd).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("saturn", out var saturn).Should().BeTrue();

            Controllarr.Core.Dat.DatFile capturedTgcdDat = null;
            List<Controllarr.Core.Dat.DatEntry> capturedTgcdEntries = null;
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.Insert(Moq.It.IsAny<Controllarr.Core.Dat.DatFile>(), Moq.It.IsAny<List<Controllarr.Core.Dat.DatEntry>>()))
                .Callback<Controllarr.Core.Dat.DatFile, List<Controllarr.Core.Dat.DatEntry>>((df, ents) =>
                {
                    if (df.Description == "tgcd")
                    {
                        capturedTgcdDat = df;
                        capturedTgcdEntries = ents;
                    }
                });

            const string tgcdXml = @"<?xml version=""1.0""?>
<datafile>
  <header>
    <name>NEC - PC Engine CD &amp; TurboGrafx CD</name>
    <version>2026-06-14</version>
    <author>redump.org</author>
  </header>
  <game name=""Kisou Louga (Japan) (Demo)"">
    <category>Demos</category>
    <rom name=""Kisou Louga (Japan) (Demo).cue"" size=""500"" crc=""aaaaaaaa"" md5=""aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"" sha1=""aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"" />
    <rom name=""Kisou Louga (Japan) (Demo) (Track 01).bin"" size=""1000"" crc=""11111111"" md5=""11111111111111111111111111111111"" sha1=""1111111111111111111111111111111111111111"" />
    <rom name=""Kisou Louga (Japan) (Demo) (Track 02).bin"" size=""2000"" crc=""22222222"" md5=""22222222222222222222222222222222"" sha1=""2222222222222222222222222222222222222222"" />
  </game>
  <game name=""Soundtrack Disc (Japan)"">
    <category>Audio</category>
    <rom name=""Soundtrack Disc (Japan).bin"" size=""3000"" crc=""33333333"" md5=""33333333333333333333333333333333"" sha1=""3333333333333333333333333333333333333333"" />
  </game>
  <game name=""[BIOS] CD-ROM System (Japan)"">
    <category>Games</category>
    <rom name=""[BIOS] CD-ROM System (Japan).bin"" size=""4000"" crc=""44444444"" md5=""44444444444444444444444444444444"" sha1=""4444444444444444444444444444444444444444"" />
  </game>
</datafile>";

            var tgcdResults = Subject.ParseRedumpXmlContent(tgcd, tgcdXml, "Redump", null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true);
            tgcdResults.Should().HaveCount(1);
            tgcdResults[0].Title.Should().Be("Kisou Louga");
            tgcdResults[0].ExpectedSha1.Should().Be("2222222222222222222222222222222222222222");
            capturedTgcdDat.Should().NotBeNull();
            capturedTgcdDat.Author.Should().Be("redump.org");
            capturedTgcdDat.Category.Should().Be("Redump");
            capturedTgcdEntries.Should().HaveCount(3);
            capturedTgcdEntries.Should().Contain(e => e.RomName.Contains("(Track 02).bin"));

            const string saturnXml = @"<?xml version=""1.0""?>
<datafile>
  <header>
    <name>Sega - Saturn</name>
    <version>2026-06-14</version>
    <author>redump.org</author>
  </header>
  <game name=""Shining Wisdom (USA) (Beta)"">
    <category>Preproduction</category>
    <rom name=""Shining Wisdom (USA) (Beta) (Track 01).bin"" size=""5000"" crc=""55555555"" md5=""55555555555555555555555555555555"" sha1=""5555555555555555555555555555555555555555"" />
    <rom name=""Shining Wisdom (USA) (Beta) (Track 02).bin"" size=""6000"" crc=""66666666"" md5=""66666666666666666666666666666666"" sha1=""6666666666666666666666666666666666666666"" />
  </game>
</datafile>";

            var saturnResults = Subject.ParseRedumpXmlContent(saturn, saturnXml, "Redump", null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true);
            saturnResults.Should().HaveCount(1);
            saturnResults[0].Title.Should().Be("Shining Wisdom");
            saturnResults[0].ExpectedSha1.Should().Be("5555555555555555555555555555555555555555");
        }

        [Test]
        public void should_keep_optical_track_02_data_tracks_and_dedupe_single_game_in_htgdb_supplement()
        {
            Subject.TryGetPlatformEntryBySlug("tgcd", out var tgcd).Should().BeTrue();

            List<Controllarr.Core.Dat.DatEntry> capturedEntries = null;
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.Insert(Moq.It.IsAny<Controllarr.Core.Dat.DatFile>(), Moq.It.IsAny<List<Controllarr.Core.Dat.DatEntry>>()))
                .Callback<Controllarr.Core.Dat.DatFile, List<Controllarr.Core.Dat.DatEntry>>((_, ents) => capturedEntries = ents);

            var smdbContent = string.Join("\n", new[]
            {
                "1111111111111111111111111111111111111111111111111111111111111111\tPC Engine CD Redump Supplement/PopfulMail (Japan)/PopfulMail (Japan) (Track 01).bin\t1111111111111111111111111111111111111111\t11111111111111111111111111111111\t11111111",
                "2222222222222222222222222222222222222222222222222222222222222222\tPC Engine CD Redump Supplement/PopfulMail (Japan)/PopfulMail (Japan) (Track 02).bin\t2222222222222222222222222222222222222222\t22222222222222222222222222222222\t22222222",
                "3333333333333333333333333333333333333333333333333333333333333333\tPC Engine CD Redump Supplement/PopfulMail (Japan)/PopfulMail (Japan) (Track 03).bin\t3333333333333333333333333333333333333333\t33333333333333333333333333333333\t33333333",
                "4444444444444444444444444444444444444444444444444444444444444444\tPC Engine CD Redump Supplement/@Non-Redump Official/Mahou no Shoujo Silky Lip (Japan) (Prototype Rev 5.0) (Telenet Japan)/Mahou no Shoujo Silky Lip (Japan) (Prototype Rev 5.0) (Telenet Japan).bin\t4444444444444444444444444444444444444444\t44444444444444444444444444444444\t44444444"
            });

            var method = typeof(GameCatalogProxy).GetMethod(
                "ParseHtgdbContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            method.Should().NotBeNull();

            var seenNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var entries = (List<GameCatalogEntry>)method.Invoke(
                Subject,
                new object[] { tgcd, smdbContent, null, seenNames, true, null });

            entries.Should().HaveCount(2);
            entries.Should().ContainSingle(e => e.Title == "PopfulMail" && e.ExpectedSha1 == "2222222222222222222222222222222222222222");
            entries.Should().ContainSingle(e => e.Title == "Mahou no Shoujo Silky Lip" && e.ExpectedSha1 == "4444444444444444444444444444444444444444");

            capturedEntries.Should().NotBeNull();
            capturedEntries.Should().HaveCount(2);
            capturedEntries.Should().ContainSingle(e => e.RomName == "PopfulMail (Japan) (Track 02).bin");
            capturedEntries.Should().ContainSingle(e => e.RomName == "Mahou no Shoujo Silky Lip (Japan) (Prototype Rev 5.0) (Telenet Japan).bin");
            capturedEntries.Should().NotContain(e => e.RomName.Contains("(Track 01).bin") || e.RomName.Contains("(Track 03).bin"));
        }

        [Test]
        public void should_map_ps1_and_multi_feed_htgdb_urls()
        {
            GameCatalogProxy.GetHtgdbSmdbUrl("ps1").Should().EndWith("PlayStation%20Redump%20Supplement.txt");
            GameCatalogProxy.GetHtgdbSmdbUrls("nes").Should().Contain(u => u.EndsWith("EverDrive%20N8%20%26%20PowerPak%20SMDB.txt"));
            GameCatalogProxy.GetHtgdbSmdbUrls("nes").Should().Contain(u => u.EndsWith("NES2.0%20SMDB.txt"));
            GameCatalogProxy.GetHtgdbSmdbUrls("neogeo").Should().Contain(u => u.EndsWith("Darksoft%20Neo%20Geo%20SMDB.txt"));
            GameCatalogProxy.GetHtgdbSmdbUrls("neogeo").Should().Contain(u => u.EndsWith("MiSTer%20Neo%20Geo%20Add-On.txt"));
        }

        [Test]
        public void should_include_redump_video_discs_in_miscellaneous_while_excluding_audio()
        {
            Subject.TryGetPlatformEntryBySlug("cdi", out var cdi).Should().BeTrue();

            List<Controllarr.Core.Dat.DatEntry> capturedEntries = null;
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.Insert(Moq.It.IsAny<Controllarr.Core.Dat.DatFile>(), Moq.It.IsAny<List<Controllarr.Core.Dat.DatEntry>>()))
                .Callback<Controllarr.Core.Dat.DatFile, List<Controllarr.Core.Dat.DatEntry>>((df, ents) =>
                {
                    if (df.Description == "cdi")
                    {
                        capturedEntries = ents;
                    }
                });

            const string cdiXml = @"<?xml version=""1.0""?>
<datafile>
  <header>
    <name>Philips - CD-i</name>
    <version>2026-05-03</version>
    <author>redump.org</author>
  </header>
  <game name=""Cure - Show (Europe) (Disc 1)"">
    <category>Video</category>
    <rom name=""Cure - Show (Europe) (Disc 1).bin"" size=""1000"" crc=""11111111"" md5=""11111111111111111111111111111111"" sha1=""1111111111111111111111111111111111111111"" />
  </game>
  <game name=""Soundtrack Disc (Europe)"">
    <category>Audio</category>
    <rom name=""Soundtrack Disc (Europe).bin"" size=""2000"" crc=""22222222"" md5=""22222222222222222222222222222222"" sha1=""2222222222222222222222222222222222222222"" />
  </game>
</datafile>";

            var results = Subject.ParseRedumpXmlContent(cdi, cdiXml, "Redump", null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true);
            results.Should().ContainSingle(e => e.Title == "Cure - Show" && e.RegionNumber == GameCatalogProxy.RegionBooksMagazinesAndSamplers);
            capturedEntries.Should().ContainSingle(e => e.RomName == "Cure - Show (Europe) (Disc 1).bin" && e.Region == "Miscellaneous");
            capturedEntries.Should().NotContain(e => e.RomName.Contains("Soundtrack Disc"));
        }

        [Test]
        public void should_not_suppress_official_retail_release_when_unlicensed_entry_shares_same_title()
        {
            Subject.TryGetPlatformEntryBySlug("atari2600", out var atari).Should().BeTrue();

            var noIntroDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9201,
                Name = "Atari - 2600 (No-Intro)",
                Category = "No-Intro"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9201,
                    GameName = "Barnstorming (Brazil) (En) (Unl)",
                    RomName = "Barnstorming (Brazil) (En) (Unl).a26",
                    Sha1 = "1111111111111111111111111111111111111111",
                    Crc32 = "11111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9201,
                    GameName = "Barnstorming (USA)",
                    RomName = "Barnstorming (USA).a26",
                    Sha1 = "2222222222222222222222222222222222222222",
                    Crc32 = "22222222"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { noIntroDat });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(atari.Slug, atari.Name, atari.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(atari.CatalogId, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "Barnstorming" && e.RegionNumber == GameCatalogProxy.RegionUnlicensed);
            tuple.Item2.Should().Contain(e => e.Title == "Barnstorming" && e.RegionNumber == GameCatalogProxy.RegionUsa);
        }

        [Test]
        public void should_prioritize_htgdb_before_tosec_and_prevent_tosec_hash_poisoning()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntryBySlug("snes", out var snes).Should().BeTrue();

            const string noIntroDat = @"clrmamepro (
	name ""Nintendo - Super Nintendo Entertainment System""
)
game (
	name ""Super Mario World (USA)""
	rom ( name ""Super Mario World (USA).sfc"" size 524288 crc 11111111 )
)";

            const string tosecDat = @"clrmamepro (
	name ""Nintendo - Super Nintendo Entertainment System""
)
game (
	name ""Super Mario World (1991)(Nintendo)(US)[h75]""
	rom ( name ""Super Mario World (1991)(Nintendo)(US)[h75].sfc"" size 524288 crc 22222222 )
)";

            const string snesSmdb = "3333333333333333333333333333333333333333333333333333333333333333\tSD2SNES/4 Hacks/Hacks - S-Z/Super Mario World Hacks/SMW Dark Man Edition (SMW Hack).sfc\t3333333333333333333333333333333333333333\t33333333333333333333333333333333\t22222222";

            Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                .Setup(c => c.Execute(Moq.It.IsAny<Controllarr.Common.Http.HttpRequest>()))
                .Returns((Controllarr.Common.Http.HttpRequest req) =>
                {
                    var uri = req.Url.ToString();
                    if (uri.Contains("/metadat/no-intro/", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), noIntroDat);
                    }

                    if (uri.Contains("/metadat/tosec/", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), tosecDat);
                    }

                    if (uri.Contains("Super%20EverDrive%20%26%20SD2SNES%20SMDB.txt", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), snesSmdb);
                    }

                    return new Controllarr.Common.Http.HttpResponse(req, new Controllarr.Common.Http.HttpHeader(), string.Empty, System.Net.HttpStatusCode.NotFound);
                });

            var tuple = Subject.GetSeriesInfo(snes.CatalogId, Language.English, null);

            tuple.Item2.Should().Contain(e => e.Title == "SMW Dark Man Edition" && e.RegionNumber == GameCatalogProxy.RegionRomHacks);
            tuple.Item2.Should().NotContain(e => e.Title == "Super Mario World" && e.FinaleType.Contains("h75"));
        }

        [Test]
        public void should_populate_unique_retroachievements_entries_when_missing_from_other_dats()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntryBySlug("uzebox", out var uzebox).Should().BeTrue();

            var libretroDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9301,
                Name = "Uzebox (Libretro DAT)",
                Category = "Libretro DAT"
            };
            var raDat = new Controllarr.Core.Dat.DatFile
            {
                Id = 9302,
                Name = "Uzebox (RetroAchievements)",
                Category = "RetroAchievements"
            };

            var datEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9301,
                    GameName = "2048",
                    RomName = "2048.uze",
                    Sha1 = "1111111111111111111111111111111111111111",
                    Crc32 = "11111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9302,
                    GameName = "2048",
                    RomName = "2048.uze",
                    Sha1 = "1111111111111111111111111111111111111111",
                    Crc32 = "11111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    DatFileId = 9302,
                    GameName = "Bomber",
                    RomName = "Bomber.uze",
                    Sha1 = "2222222222222222222222222222222222222222",
                    Crc32 = "22222222"
                }
            };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { libretroDat, raDat });

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(s => s.GetEntriesForPlatform(uzebox.Slug, uzebox.Name, uzebox.LibretroSystemName))
                .Returns(datEntries);

            var tuple = Subject.GetSeriesInfo(uzebox.CatalogId, Language.English, null);

            tuple.Item2.Should().ContainSingle(e => e.Title == "2048");
            tuple.Item2.Should().ContainSingle(e => e.Title == "Bomber");
        }

        [Test]
        public void should_filter_virtual_console_and_wiiware_entries_from_shared_digital_dat_cache()
        {
            var sharedEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry { GameName = "Super Mario 64 (USA) (N64) (Virtual Console)", RomName = "sm64.wad", Crc32 = "11111111" },
                new Controllarr.Core.Dat.DatEntry { GameName = "Viral Survival (Europe) (WiiWare)", RomName = "viral.wad", Crc32 = "22222222" },
                new Controllarr.Core.Dat.DatEntry { GameName = "Pop'n Music - DLC 2 (Japan) (Virtual Console) (DLC)", RomName = "pop_dlc.wad", Crc32 = "33333333" }
            };

            var wiiVcFiltered = GameCatalogProxy.FilterAddonEntriesFromRemoteDatCache("wiivc", "No-Intro Wii Virtual Console", sharedEntries);
            wiiVcFiltered.Should().ContainSingle(e => e.Crc32 == "11111111");

            var wiiWareFiltered = GameCatalogProxy.FilterAddonEntriesFromRemoteDatCache("wiiware", "No-Intro WiiWare", sharedEntries);
            wiiWareFiltered.Should().ContainSingle(e => e.Crc32 == "22222222");
        }

        [Test]
        public void should_route_sufamiturbo_st_bios_and_satellaview_bad_dumps_accurately()
        {
            const string sufamiBiosPath = "SD2SNES/3 BS-X Satellaview & Sufami Turbo/Sufami Turbo/Bishoujo Senshi Sailor Moon S - Fuwa Fuwa Panic 2 + ST BIOS (ST) [h1].sfc";
            const string sufamiBiosName = "Bishoujo Senshi Sailor Moon S - Fuwa Fuwa Panic 2 + ST BIOS (ST) [h1].sfc";
            const string sufamiOverdumpPath = "SD2SNES/3 BS-X Satellaview & Sufami Turbo/Sufami Turbo/Crayon Shin-chan - Nagagutsu Dobon!! (ST) [o1].sfc";
            const string sufamiOverdumpName = "Crayon Shin-chan - Nagagutsu Dobon!! (ST) [o1].sfc";
            const string bsBadDumpPath = "SD2SNES/3 BS-X Satellaview & Sufami Turbo/BS-X Unpatched - SD2SNES-Only/BS Dragon Quest I (Japan) (SoundLink) [b].bs";
            const string bsBadDumpName = "BS Dragon Quest I (Japan) (SoundLink) [b].bs";

            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("sufamiturbo", sufamiBiosPath, sufamiBiosName).Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("satellaview", sufamiBiosPath, sufamiBiosName).Should().BeTrue();
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("snes", sufamiBiosPath, sufamiBiosName).Should().BeTrue();

            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("sufamiturbo", sufamiOverdumpPath, sufamiOverdumpName).Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("satellaview", bsBadDumpPath, bsBadDumpName).Should().BeFalse();
            GameCatalogProxy.ShouldSkipSmdbPathForPlatform("sufamiturbo", bsBadDumpPath, bsBadDumpName).Should().BeTrue();

            Controllarr.Core.Games.RegionHelper.IsBios(sufamiBiosName, null, null, sufamiBiosPath).Should().BeFalse();
            GameCatalogProxy.IsValidGameTitle(sufamiOverdumpName, allowBadDumpTags: true).Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle(bsBadDumpName, allowBadDumpTags: true).Should().BeTrue();
            GameCatalogProxy.IsValidGameTitle(bsBadDumpName, allowBadDumpTags: false).Should().BeFalse();

            Subject.TryGetPlatformEntryBySlug("satellaview", out var satellaview).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("sufamiturbo", out var sufamiturbo).Should().BeTrue();

            var smdbMethod = typeof(GameCatalogProxy).GetMethod(
                "ParseHtgdbContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            smdbMethod.Should().NotBeNull();

            var stLine = $"1111111111111111111111111111111111111111111111111111111111111111\t{sufamiBiosPath}\t1111111111111111111111111111111111111111\t11111111111111111111111111111111\t11111111\n" +
                         $"2222222222222222222222222222222222222222222222222222222222222222\t{sufamiOverdumpPath}\t2222222222222222222222222222222222222222\t22222222222222222222222222222222\t22222222";
            var stEntries = (List<GameCatalogEntry>)smdbMethod.Invoke(
                Subject,
                new object[] { sufamiturbo, stLine, null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true, null });
            stEntries.Should().HaveCount(2);

            var bsLine = $"3333333333333333333333333333333333333333333333333333333333333333\t{bsBadDumpPath}\t3333333333333333333333333333333333333333\t33333333333333333333333333333333\t33333333";
            var bsEntries = (List<GameCatalogEntry>)smdbMethod.Invoke(
                Subject,
                new object[] { satellaview, bsLine, null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true, null });
            bsEntries.Should().ContainSingle(e => e.Title == "BS Dragon Quest I" && !e.IsLatestRevision);
        }

        [Test]
        public void should_include_snes_msu1_and_genesis_megasd_md_plus_without_audio_or_duplicates()
        {
            var genesisUrls = GameCatalogProxy.GetHtgdbSmdbUrls("genesis");
            genesisUrls.Should().Contain(u => u.Contains("MegaSD%20SMDB.txt"));

            var smdbMethod = typeof(GameCatalogProxy).GetMethod(
                "ParseHtgdbContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            smdbMethod.Should().NotBeNull();

            Subject.TryGetPlatformEntryBySlug("snes", out var snes).Should().BeTrue();
            var snesSmdb =
                "1111111111111111111111111111111111111111111111111111111111111111\tSD2SNES/2 Unlicensed & Homebrew/NES-to-SNES/MSU-1/Mega Man IV (REV-F infidelity)/mmiv_msu1.sfc\t1111111111111111111111111111111111111111\t11111111111111111111111111111111\t11111111\t2097152\n" +
                "2222222222222222222222222222222222222222222222222222222222222222\tSD2SNES/2 Unlicensed & Homebrew/NES-to-SNES/MSU-1/Mega Man IV (REV-F infidelity)/mmiv_msu1.msu\t2222222222222222222222222222222222222222\t22222222222222222222222222222222\t22222222\t1000\n" +
                "3333333333333333333333333333333333333333333333333333333333333333\tSD2SNES/2 Unlicensed & Homebrew/NES-to-SNES/MSU-1/Mega Man IV (REV-F infidelity)/mmiv_msu1-1.pcm\t3333333333333333333333333333333333333333\t33333333333333333333333333333333\t33333333\t500000\n" +
                "4444444444444444444444444444444444444444444444444444444444444444\tSD2SNES/2 Unlicensed & Homebrew/NES-to-SNES/MSU-1/Mega Man IV (REV-F infidelity)/manifest.bml\t4444444444444444444444444444444444444444\t44444444444444444444444444444444\t44444444\t1579\n" +
                "5555555555555555555555555555555555555555555555555555555555555555\tSD2SNES/4 Translations/Non-English/Spanish/Secret of Mana (U) (V1.0) [T+Spa102%_2018_MSU1Edition_magno].sfc\t5555555555555555555555555555555555555555\t55555555555555555555555555555555\t55555555\t2097152\n";

            var snesEntries = (List<GameCatalogEntry>)smdbMethod.Invoke(
                Subject,
                new object[] { snes, snesSmdb, null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) });

            snesEntries.Should().HaveCount(2);
            snesEntries.Should().Contain(e => e.Title == "Mega Man IV" && e.RegionNumber == GameCatalogProxy.RegionRomHacks && e.NoIntroName.Contains("MSU-1"));
            snesEntries.Should().Contain(e => e.Title == "Secret of Mana" && e.RegionNumber == GameCatalogProxy.RegionTranslations);

            Subject.TryGetPlatformEntryBySlug("genesis", out var genesis).Should().BeTrue();
            var megaSdSmdb =
                "aaaa111111111111111111111111111111111111111111111111111111111111\tMegaSD/3 MegaSD MD+/Michael Jackson's Moonwalker - Instrumental MD+/Michael Jackson's Moonwalker.md\taaaa111111111111111111111111111111111111\taaaa1111111111111111111111111111\taaaa1111\t524288\n" +
                "bbbb222222222222222222222222222222222222222222222222222222222222\tMegaSD/3 MegaSD MD+/Michael Jackson's Moonwalker - Vocals MD+/Michael Jackson's Moonwalker.md\tbbbb222222222222222222222222222222222222\tbbbb2222222222222222222222222222\tbbbb2222\t524288\n" +
                "cccc333333333333333333333333333333333333333333333333333333333333\tMegaSD/3 MegaSD MD+/OutRun Arcade OST & Pyron Color Restoration MD+/OutRun (USA, Europe) CDDA.md\tcccc333333333333333333333333333333333333\tcccc3333333333333333333333333333\tcccc3333\t1048576\n" +
                "cccc333333333333333333333333333333333333333333333333333333333333\tMegaSD/3 MegaSD MD+/OutRun Arranged MD+/OutRun (USA, Europe) CDDA.md\tcccc333333333333333333333333333333333333\tcccc3333333333333333333333333333\tcccc3333\t1048576\n" +
                "dddd444444444444444444444444444444444444444444444444444444444444\tMegaSD/3 MegaSD MD+/OutRun Arranged MD+/01.wav\tdddd444444444444444444444444444444444444\tdddd4444444444444444444444444444\tdddd4444\t500000\n" +
                "eeee555555555555555555555555555555555555555555555555555555555555\tMegaSD/3 MegaSD MD+/OutRun Arranged MD+/OutRun.cue\teeee555555555555555555555555555555555555\teeee5555555555555555555555555555\teeee5555\t450\n" +
                "ffff666666666666666666666666666666666666666666666666666666666666\tMegaSD/3 Sega 32X/Doom (USA).32x\tffff666666666666666666666666666666666666\tffff6666666666666666666666666666\tffff6666\t3145728\n" +
                "1234567812345678123456781234567812345678123456781234567812345678\tMegaSD/3 Sega CD/Sonic CD (USA).bin\t1234567812345678123456781234567812345678\t12345678123456781234567812345678\t12345678\t10000000\n" +
                "8765432187654321876543218765432187654321876543218765432187654321\tMegaSD/3 Sega Master System/Alex Kidd (USA).sms\t8765432187654321876543218765432187654321\t87654321876543218765432187654321\t87654321\t131072\n";

            var genesisEntries = (List<GameCatalogEntry>)smdbMethod.Invoke(
                Subject,
                new object[] { genesis, megaSdSmdb, null, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) });

            genesisEntries.Should().HaveCount(3);
            genesisEntries.Should().Contain(e => e.NoIntroName.Contains("Instrumental MD+") && e.RegionNumber == GameCatalogProxy.RegionRomHacks);
            genesisEntries.Should().Contain(e => e.NoIntroName.Contains("Vocals MD+") && e.RegionNumber == GameCatalogProxy.RegionRomHacks);
            genesisEntries.Should().ContainSingle(e => e.ExpectedSha256 == "cccc333333333333333333333333333333333333333333333333333333333333" && e.RegionNumber == GameCatalogProxy.RegionRomHacks);
        }

        [Test]
        public void should_retain_virtual_console_dlc_and_pair_nswdb_dlc_by_title_id()
        {
            var vcEntries = new List<Controllarr.Core.Dat.DatEntry>
            {
                new Controllarr.Core.Dat.DatEntry
                {
                    GameName = "Super Mario Bros. (USA) (NES) (Virtual Console)",
                    RomName = "Super Mario Bros. (USA) (NES) (Virtual Console).wad",
                    Crc32 = "11111111"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    GameName = "Super Mario Bros. (USA) (NES) (Virtual Console) (DLC)",
                    RomName = "Super Mario Bros. (USA) (NES) (Virtual Console) (DLC).wad",
                    Crc32 = "22222222"
                },
                new Controllarr.Core.Dat.DatEntry
                {
                    GameName = "World of Goo (USA) (WiiWare)",
                    RomName = "World of Goo (USA) (WiiWare).wad",
                    Crc32 = "33333333"
                }
            };

            var filteredVc = GameCatalogProxy.FilterAddonEntriesFromRemoteDatCache("wiivc", "No-Intro Wii Virtual Console", vcEntries);
            filteredVc.Should().HaveCount(2);
            filteredVc.Should().Contain(e => e.Crc32 == "22222222");

            Subject.TryGetPlatformEntryBySlug("switch", out var switchPlatform).Should().BeTrue();
            var nswdbXml = @"<releases>
  <release><name>Wer Weiss Denn Sowas</name><region>GER</region><serial>LA-H-AQCLA</serial><titleid>010075400B220000</titleid><imgcrc>AAAAAAAA</imgcrc><type>1</type></release>
  <release><name>Wer Weiss Denn Sowas *DLC*</name><region>GER</region><serial>LA-H-AQCLA</serial><titleid>010075400B221001</titleid><imgcrc>E5F2E5DA</imgcrc><type>3</type></release>
</releases>";

            var nswdbMethod = typeof(GameCatalogProxy).GetMethod(
                "ParseNswdbXmlContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            nswdbMethod.Should().NotBeNull();

            var parsedSwitch = (List<GameCatalogEntry>)nswdbMethod.Invoke(
                Subject,
                new object[] { switchPlatform, nswdbXml, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase), true, new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) });
            parsedSwitch.Should().HaveCount(2);
            var dlc = parsedSwitch.Single(e => e.TitleId == "010075400B221001");
            dlc.NoIntroName.Should().Contain("(DLC)");

            GameCatalogProxy.PairDlcWithBaseGames(parsedSwitch);
            parsedSwitch.Should().HaveCount(2);
            parsedSwitch.Single(e => e.TitleId == "010075400B221001").Title.Should().Be("Wer Weiss Denn Sowas");
        }

        [Test]
        public void should_route_gametdb_digital_channels_homebrew_and_custom_accurately()
        {
            Subject.TryGetPlatformEntryBySlug("3dseshop", out var eshop3ds).Should().BeTrue();
            var xml3ds = @"<xml>
  <game name=""Pushmo (USA)""><id>AKCE</id><type>3DSWare</type><region>USA</region><locale lang=""EN""><title>Pushmo</title></locale><rom crc=""11110001"" name=""Pushmo.cia"" size=""1000"" /></game>
  <game name=""Stretchmo (USA)""><id>BMNE</id><type>New3DSWare</type><region>USA</region><locale lang=""EN""><title>Stretchmo</title></locale><rom crc=""11110002"" name=""Stretchmo.cia"" size=""1000"" /></game>
</xml>";
            var games3ds = Subject.ParseGameTdbXmlContent(eshop3ds, xml3ds, new HashSet<string>());
            games3ds.Should().HaveCount(2);

            Subject.TryGetPlatformEntryBySlug("ps3psn", out var ps3Psn).Should().BeTrue();
            GameCatalogProxy.GetGameTdbUrl("ps3psn").Should().Be("https://www.gametdb.com/ps3tdb.zip");
            var xmlPs3 = @"<xml>
  <game name=""Resistance 2 (USA)""><id>NPUA80247</id><type>SEN</type><region>USA</region><locale lang=""EN""><title>Resistance 2</title></locale><rom crc=""22220001"" name=""Resistance2.pkg"" size=""1000"" /></game>
</xml>";
            var gamesPs3 = Subject.ParseGameTdbXmlContent(ps3Psn, xmlPs3, new HashSet<string>());
            gamesPs3.Should().ContainSingle(g => g.Title == "Resistance 2");

            Subject.TryGetPlatformEntryBySlug("wii", out var wii).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("wiiware", out var wiiWare).Should().BeTrue();
            var xmlWii = @"<xml>
  <game name=""Wii Shop Channel (USA)""><id>HABA</id><type>Channel</type><region>USA</region><locale lang=""EN""><title>Wii Shop Channel</title></locale><rom crc=""33330001"" name=""WiiShop.wad"" size=""1000"" /></game>
  <game name=""Homebrew Channel (USA)""><id>LULZ</id><type>Homebrew</type><region>USA</region><locale lang=""EN""><title>Homebrew Channel</title></locale><rom crc=""33330002"" name=""HomebrewChannel.wad"" size=""1000"" /></game>
  <game name=""Captain Rainbow [Eng] (USA)""><id>R7CE01</id><type>CUSTOM</type><region>USA</region><locale lang=""EN""><title>Captain Rainbow [Eng]</title></locale><rom crc=""33330003"" name=""CaptainRainbow.iso"" size=""1000"" /></game>
  <game name=""Wii Freeloader (Europe)""><id>RFLPWK</id><type>CUSTOM</type><region>Europe</region><locale lang=""EN""><title>Wii Freeloader</title></locale><rom crc=""33330004"" name=""WiiFreeloader.iso"" size=""1000"" /></game>
  <game name=""Metroid: Other M-Maxximum Edition- (USA)""><id>R3MEM1</id><type>CUSTOM</type><region>USA</region><locale lang=""EN""><title>Metroid: Other M-Maxximum Edition-</title></locale><rom crc=""33330005"" name=""OtherMMax.iso"" size=""1000"" /></game>
</xml>";

            var wiiGames = Subject.ParseGameTdbXmlContent(wii, xmlWii, new HashSet<string>());
            wiiGames.Should().NotContain(g => g.Title.Contains("Wii Shop Channel"));
            wiiGames.Should().Contain(g => g.Title.Contains("Captain Rainbow") && g.RegionNumber == GameCatalogProxy.RegionTranslations);
            wiiGames.Should().Contain(g => g.Title.Contains("Wii Freeloader") && g.RegionNumber == GameCatalogProxy.RegionUtilities);
            wiiGames.Should().Contain(g => g.Title.Contains("Other M-Maxximum Edition") && g.RegionNumber == GameCatalogProxy.RegionRomHacks);

            var wiiWareGames = Subject.ParseGameTdbXmlContent(wiiWare, xmlWii, new HashSet<string>());
            wiiWareGames.Should().Contain(g => g.Title == "Wii Shop Channel" && g.RegionNumber == GameCatalogProxy.RegionUtilities);
            wiiWareGames.Should().Contain(g => g.Title == "Homebrew Channel" && g.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew);

            Controllarr.Core.Games.RegionHelper.IsTestOrUtility("Fairchild Channel F").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsTestOrUtility("Space Channel 5 (USA)").Should().BeFalse();
            Controllarr.Core.Games.RegionHelper.IsTestOrUtility("Wii Shop Channel (USA) (Channel)").Should().BeTrue();
        }

        [Test]
        public void should_parse_nopaystation_multi_tsv_and_keep_standalone_themes_in_miscellaneous()
        {
            var vitaFeeds = GameCatalogProxy.GetNoPayStationTsvFeeds("psvita");
            vitaFeeds.Select(f => f.FeedKind).Should().Equal("Game", "DLC", "Update", "Theme", "Demo");

            var pspFeeds = GameCatalogProxy.GetNoPayStationTsvFeeds("psp");
            pspFeeds.Select(f => f.FeedKind).Should().NotContain("Game");
            var ps3Feeds = GameCatalogProxy.GetNoPayStationTsvFeeds("ps3");
            ps3Feeds.Select(f => f.FeedKind).Should().NotContain("Game");

            Subject.TryGetPlatformEntryBySlug("psvita", out var vitaPlatform).Should().BeTrue();
            var sharedDat = new List<Controllarr.Core.Dat.DatEntry>();
            var seenNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var seenHashes = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            var gamesTsv =
                "Title ID\tRegion\tName\tPKG direct link\tContent ID\tFile Size\tSHA256\n" +
                "PCSA00001\tUS\tModNation Racers: Road Trip\thttp://example/g.pkg\tUP9000-PCSA00001_00-0\t1000\taaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\n" +
                "PCSA00002\tUS\tHashless Entry\thttp://example/h.pkg\tUP9000-PCSA00002_00-0\t1000\t\n";
            var dlcsTsv =
                "Title ID\tRegion\tName\tPKG direct link\tContent ID\tFile Size\tSHA256\n" +
                "PCSA00001\tUS\tUnlock All Code\thttp://example/d.pkg\tUP9000-PCSA00001_00-D\t1024\tbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\n";
            var updatesTsv =
                "Title ID\tRegion\tName\tUpdate Version\tRequired FW VERSION\tPKG direct link\tLast Modification Date\tFile Size\tSHA256\n" +
                "PCSA00001\tUS\tModNation Racers: Road Trip\t1.01\t1.52\thttp://example/u.pkg\t2019-01-01\t2048\tcccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc\n";
            var themesTsv =
                "Title ID\tRegion\tName\tPKG direct link\tContent ID\tFile Size\tSHA256\n" +
                "PCSA99999\tUS\tStandalone Console Theme\thttp://example/t.pkg\tUP9000-PCSA99999_00-T\t4096\tdddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd\n";

            var allEntries = new List<GameCatalogEntry>();
            allEntries.AddRange(Subject.ParseNoPayStationTsvContent(vitaPlatform, gamesTsv, seenNames, false, seenHashes, "Game", sharedDat));
            allEntries.AddRange(Subject.ParseNoPayStationTsvContent(vitaPlatform, dlcsTsv, seenNames, false, seenHashes, "DLC", sharedDat));
            allEntries.AddRange(Subject.ParseNoPayStationTsvContent(vitaPlatform, updatesTsv, seenNames, false, seenHashes, "Update", sharedDat));
            allEntries.AddRange(Subject.ParseNoPayStationTsvContent(vitaPlatform, themesTsv, seenNames, false, seenHashes, "Theme", sharedDat));

            sharedDat.Should().HaveCount(4);
            allEntries.Should().HaveCount(4);
            allEntries.Should().NotContain(e => e.Title.Contains("Hashless"));
            allEntries.Single(e => e.TitleId == "PCSA00001" && e.ExpectedSha256.StartsWith("aaa")).Should().NotBeNull();

            GameCatalogProxy.PairDlcWithBaseGames(allEntries);
            allEntries.Should().HaveCount(4);
            allEntries.Single(e => e.ExpectedSha256.StartsWith("bbb")).Title.Should().Be("ModNation Racers: Road Trip");
            allEntries.Single(e => e.ExpectedSha256.StartsWith("ccc")).RevisionTag.Should().Contain("Update");
            var standaloneTheme = allEntries.Single(e => e.ExpectedSha256.StartsWith("ddd"));
            standaloneTheme.RegionNumber.Should().Be(GameCatalogProxy.RegionBooksMagazinesAndSamplers);
            standaloneTheme.RevisionTag.Should().Be("Theme");

            var wiiuAddonFeeds = GameCatalogProxy.BuildSiblingAddonDatFeedsForRetailPlatform("wiiu");
            wiiuAddonFeeds.Should().ContainSingle(f => f.SourceLabel == "No-Intro Wii U Updates & DLC");
            var ds3AddonFeeds = GameCatalogProxy.BuildSiblingAddonDatFeedsForRetailPlatform("3ds");
            ds3AddonFeeds.Select(f => f.SourceLabel).Distinct().Should().HaveCount(2);
        }

        [Test]
        public void should_assign_deterministic_fallback_catalog_id_on_primary_hash_collision_for_snes_and_gb()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntryBySlug("snes", out var snesPlatform).Should().BeTrue();
            Subject.TryGetPlatformEntryBySlug("gb", out var gbPlatform).Should().BeTrue();

            var snesDatFile = new Controllarr.Core.Dat.DatFile { Id = 9101, Name = "Nintendo - Super Nintendo Entertainment System (HTGDB)", Category = "HTGDB" };
            var gbDatFile = new Controllarr.Core.Dat.DatFile { Id = 9102, Name = "Nintendo - Game Boy (ROM Hacks & Translations)", Category = "ROM Hacks & Translations" };

            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { snesDatFile, gbDatFile });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("snes", snesPlatform.Name, snesPlatform.LibretroSystemName))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry { DatFileId = 9101, GameName = "Seiken Densetsu 2 (Japan)", RomName = "Seiken Densetsu 2 (Japan).sfc", Crc32 = "1111aaaa" },
                    new Controllarr.Core.Dat.DatEntry { DatFileId = 9101, GameName = "Star Ocean (J) T+Eng v1.0 DeJap", RomName = "Star Ocean (J) T+Eng v1.0 DeJap.sfc", Crc32 = "6ba9e08d" }
                });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("gb", gbPlatform.Name, gbPlatform.LibretroSystemName))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry { DatFileId = 9102, GameName = "Popeye (Japan) (En)", RomName = "Popeye (Japan) (En).gb", Crc32 = "2222bbbb" },
                    new Controllarr.Core.Dat.DatEntry { DatFileId = 9102, GameName = "Little Master - Raikuban no Densetsu (Japan) [T-En by Zatos Hacks]", RomName = "Little Master - Raikuban no Densetsu (Japan).gb", Crc32 = "eff41b9c" }
                });

            var snesTuple = Subject.GetSeriesInfo(snesPlatform.CatalogId, Language.English, null);
            snesTuple.Item2.Should().Contain(g => g.Overview.Contains("Seiken Densetsu 2 (Japan)"));
            snesTuple.Item2.Should().Contain(g => g.Overview.Contains("Star Ocean (J) T+Eng v1.0 DeJap"));
            var starOcean = snesTuple.Item2.Single(g => g.Overview.Contains("Star Ocean (J) T+Eng v1.0 DeJap"));
            var seiken = snesTuple.Item2.Single(g => g.Overview.Contains("Seiken Densetsu 2 (Japan)"));
            starOcean.CatalogId.Should().NotBe(seiken.CatalogId);
            starOcean.CatalogId.Should().BeGreaterOrEqualTo(1000000);
            Subject.TryFindGameByHash(snesPlatform.CatalogId, null, null, null, "6ba9e08d", out var foundStarOcean).Should().BeTrue();
            foundStarOcean.CatalogId.Should().Be(starOcean.CatalogId);

            var gbTuple = Subject.GetSeriesInfo(gbPlatform.CatalogId, Language.English, null);
            gbTuple.Item2.Should().Contain(g => g.Overview.Contains("Popeye (Japan) (En)"));
            gbTuple.Item2.Should().Contain(g => g.Overview.Contains("Little Master - Raikuban no Densetsu (Japan) [T-En by Zatos Hacks]"));
            var littleMaster = gbTuple.Item2.Single(g => g.Overview.Contains("Little Master - Raikuban no Densetsu (Japan) [T-En by Zatos Hacks]"));
            var popeye = gbTuple.Item2.Single(g => g.Overview.Contains("Popeye (Japan) (En)"));
            littleMaster.CatalogId.Should().NotBe(popeye.CatalogId);
            littleMaster.CatalogId.Should().BeGreaterOrEqualTo(1000000);
            Subject.TryFindGameByHash(gbPlatform.CatalogId, null, null, null, "eff41b9c", out var foundLittleMaster).Should().BeTrue();
            foundLittleMaster.CatalogId.Should().Be(littleMaster.CatalogId);
        }

        [Test]
        public void should_rescue_jaguarcd_shared_track_1_games_in_redump_xml_and_cached_dats()
        {
            Subject.InvalidatePlatformCache();
            Subject.TryGetPlatformEntryBySlug("jaguarcd", out var jagPlatform).Should().BeTrue();

            var xml = @"<datafile>
  <header><name>Atari - Jaguar CD</name><version>2026-12-20</version></header>
  <game name=""Ants (USA) (Unl)"">
    <category>Games</category>
    <rom name=""Ants (USA) (Unl).cue"" size=""200"" crc=""10000001"" sha1=""0000000000000000000000000000000000000001"" />
    <rom name=""Ants (USA) (Unl) (Track 1).bin"" size=""7869792"" crc=""4782c4bf"" sha1=""8c0b136243a96d22a10b7179e4ee9c9b0737b976"" />
    <rom name=""Ants (USA) (Unl) (Track 2).bin"" size=""100000"" crc=""10000002"" sha1=""0000000000000000000000000000000000000002"" />
  </game>
  <game name=""Klax (USA) (Unl)"">
    <category>Games</category>
    <rom name=""Klax (USA) (Unl).cue"" size=""554"" crc=""3c092a9f"" sha1=""ad1c49d88937f6a8c7be5f15757f91be2a7ea01d"" />
    <rom name=""Klax (USA) (Unl) (Track 1).bin"" size=""7869792"" crc=""4782c4bf"" sha1=""8c0b136243a96d22a10b7179e4ee9c9b0737b976"" />
    <rom name=""Klax (USA) (Unl) (Track 2).bin"" size=""2102688"" crc=""5689b8ad"" sha1=""70315cb154d30c56e3e33c030e22a4cab06f56bf"" />
  </game>
  <game name=""Elansar (Europe) (En,Fr,De,Es) (Unl)"">
    <category>Games</category>
    <rom name=""Elansar (Europe) (En,Fr,De,Es) (Unl).cue"" size=""200"" crc=""20000001"" sha1=""0000000000000000000000000000000000000011"" />
    <rom name=""Elansar (Europe) (En,Fr,De,Es) (Unl) (Track 1).bin"" size=""15883056"" crc=""cdadfb66"" sha1=""f7a1079848ec374a4732bb66efeb3d19d4b2add9"" />
  </game>
  <game name=""Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl)"">
    <category>Games</category>
    <rom name=""Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl).cue"" size=""2206"" crc=""079ef411"" sha1=""a967313d32e8e38ed8b8ade3944775148184dad3"" />
    <rom name=""Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl) (Track 01).bin"" size=""15883056"" crc=""cdadfb66"" sha1=""f7a1079848ec374a4732bb66efeb3d19d4b2add9"" />
    <rom name=""Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl) (Track 02).bin"" size=""710304"" crc=""4e98da56"" sha1=""0920187f3ad5c230f7a98bceae3407bcd558ce45"" />
  </game>
</datafile>";

            var parsed = Subject.ParseRedumpXmlContent(
                jagPlatform,
                xml,
                "Redump",
                releaseYearLookup: null,
                seenNames: new HashSet<string>(System.StringComparer.OrdinalIgnoreCase),
                forceRefresh: false,
                seenHashes: new HashSet<string>(System.StringComparer.OrdinalIgnoreCase));

            parsed.Select(g => g.NoIntroName).Should().Contain(new[]
            {
                "Ants (USA) (Unl)",
                "Klax (USA) (Unl)",
                "Elansar (Europe) (En,Fr,De,Es) (Unl)",
                "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl)"
            });
            parsed.Single(g => g.NoIntroName == "Klax (USA) (Unl)").ExpectedCrc32.Should().Be("5689b8ad");
            parsed.Single(g => g.NoIntroName == "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl)").ExpectedCrc32.Should().Be("4e98da56");

            var redumpDatFile = new Controllarr.Core.Dat.DatFile { Id = 1595, Name = "Atari - Jaguar CD (Redump)", Category = "Redump" };
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetAllDatFiles())
                .Returns(new List<Controllarr.Core.Dat.DatFile> { redumpDatFile });
            Mocker.GetMock<Controllarr.Core.Dat.IDatCacheService>()
                .Setup(d => d.GetEntriesForPlatform("jaguarcd", jagPlatform.Name, jagPlatform.LibretroSystemName))
                .Returns(new List<Controllarr.Core.Dat.DatEntry>
                {
                    new Controllarr.Core.Dat.DatEntry { DatFileId = 1595, GameName = "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl)", RomName = "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl).cue", Crc32 = "079ef411" },
                    new Controllarr.Core.Dat.DatEntry { DatFileId = 1595, GameName = "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl)", RomName = "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl) (Track 02).bin", Crc32 = "4e98da56" },
                    new Controllarr.Core.Dat.DatEntry { DatFileId = 1595, GameName = "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl)", RomName = "Philia - The Sequel to Elansar (Europe) (En,Fr) (Unl) (Track 03).bin", Crc32 = "e94fede8" }
                });

            var cachedTuple = Subject.GetSeriesInfo(jagPlatform.CatalogId, Language.English, null);
            cachedTuple.Item2.Where(g => g.Overview.Contains("Philia - The Sequel to Elansar")).Should().ContainSingle();
        }

        [Test]
        public void should_strip_wad_extension_in_strip_known_rom_extension()
        {
            GameCatalogProxy.StripKnownRomExtension("Viral Survival (Europe) (WiiWare).wad")
                .Should().Be("Viral Survival (Europe) (WiiWare)");
        }

        [Test]
        public void should_retry_transient_aborts_three_times_and_fail_fast_on_404()
        {
            var prevDelay = GameCatalogProxy.RemoteFetchRetryBaseDelay;
            try
            {
                GameCatalogProxy.RemoteFetchRetryBaseDelay = System.TimeSpan.Zero;
                var retryMethod = typeof(GameCatalogProxy).GetMethod(
                    "TryFetchRemoteWithRetry",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                retryMethod.Should().NotBeNull();

                var transientAttempts = 0;
                Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                    .Setup(h => h.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("PSP_DLCS.tsv"))))
                    .Returns((Controllarr.Common.Http.HttpRequest req) =>
                    {
                        transientAttempts++;
                        if (transientAttempts < 3)
                        {
                            throw new System.Net.Http.HttpRequestException("The request was aborted.");
                        }

                        return new Controllarr.Common.Http.HttpResponse(
                            req,
                            new Controllarr.Common.Http.HttpHeader(),
                            "ok-tsv",
                            System.Net.HttpStatusCode.OK);
                    });

                var okTuple = ((byte[] Bytes, string Content))retryMethod.Invoke(
                    Subject,
                    new object[] { "https://nopaystation.com/tsv/PSP_DLCS.tsv", System.TimeSpan.FromSeconds(5), "PSP", true });
                transientAttempts.Should().Be(3);
                okTuple.Content.Should().Be("ok-tsv");

                var notFoundAttempts = 0;
                Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                    .Setup(h => h.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("MISSING_404.tsv"))))
                    .Returns((Controllarr.Common.Http.HttpRequest req) =>
                    {
                        notFoundAttempts++;
                        return new Controllarr.Common.Http.HttpResponse(
                            req,
                            new Controllarr.Common.Http.HttpHeader(),
                            "not found",
                            System.Net.HttpStatusCode.NotFound);
                    });

                var nfTuple = ((byte[] Bytes, string Content))retryMethod.Invoke(
                    Subject,
                    new object[] { "https://nopaystation.com/tsv/MISSING_404.tsv", System.TimeSpan.FromSeconds(5), "PSP", true });
                notFoundAttempts.Should().Be(1);
                nfTuple.Content.Should().BeNull();
            }
            finally
            {
                GameCatalogProxy.RemoteFetchRetryBaseDelay = prevDelay;
            }
        }

        [Test]
        public void should_trip_host_circuit_breaker_after_consecutive_timeouts()
        {
            var prevDelay = GameCatalogProxy.RemoteFetchRetryBaseDelay;
            GameCatalogProxy.RemoteFetchRetryBaseDelay = System.TimeSpan.Zero;

            try
            {
                var retryMethod = typeof(GameCatalogProxy).GetMethod(
                    "TryFetchRemoteWithRetry",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                retryMethod.Should().NotBeNull();

                var calls = 0;
                Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                    .Setup(h => h.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("redump.org"))))
                    .Returns((Controllarr.Common.Http.HttpRequest req) =>
                    {
                        calls++;
                        req.RequestTimeout.Should().BeLessThanOrEqualTo(System.TimeSpan.FromSeconds(15));
                        throw new System.Net.WebException("Http request timed out");
                    });

                using (GameCatalogProxy.BeginInitialLaunchFastFailScope())
                {
                    // 2 consecutive redump.org failures (2 attempts each = 4 calls) should trip the 5-minute host circuit breaker
                    retryMethod.Invoke(Subject, new object[] { "http://redump.org/datfile/wii/", System.TimeSpan.FromSeconds(45), "Nintendo Wii", true });
                    retryMethod.Invoke(Subject, new object[] { "http://redump.org/datfile/gc/", System.TimeSpan.FromSeconds(45), "Nintendo GameCube", true });
                    calls.Should().Be(4);

                    // 3rd redump.org URL should be skipped immediately without calling IHttpClient
                    retryMethod.Invoke(Subject, new object[] { "http://redump.org/datfile/psx/", System.TimeSpan.FromSeconds(45), "Sony PlayStation", true });
                    calls.Should().Be(4);
                }
            }
            finally
            {
                GameCatalogProxy.RemoteFetchRetryBaseDelay = prevDelay;
            }
        }

        [Test]
        public void should_not_trip_host_circuit_breaker_outside_initial_launch()
        {
            var prevDelay = GameCatalogProxy.RemoteFetchRetryBaseDelay;
            GameCatalogProxy.RemoteFetchRetryBaseDelay = System.TimeSpan.Zero;

            try
            {
                var retryMethod = typeof(GameCatalogProxy).GetMethod(
                    "TryFetchRemoteWithRetry",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                retryMethod.Should().NotBeNull();

                var calls = 0;
                Mocker.GetMock<Controllarr.Common.Http.IHttpClient>()
                    .Setup(h => h.Execute(Moq.It.Is<Controllarr.Common.Http.HttpRequest>(r => r.Url.FullUri.Contains("redump.org"))))
                    .Returns((Controllarr.Common.Http.HttpRequest req) =>
                    {
                        calls++;
                        req.RequestTimeout.Should().Be(System.TimeSpan.FromSeconds(45));
                        throw new System.Net.WebException("Http request timed out");
                    });

                retryMethod.Invoke(Subject, new object[] { "http://redump.org/datfile/wii/", System.TimeSpan.FromSeconds(45), "Nintendo Wii", true });
                retryMethod.Invoke(Subject, new object[] { "http://redump.org/datfile/gc/", System.TimeSpan.FromSeconds(45), "Nintendo GameCube", true });
                retryMethod.Invoke(Subject, new object[] { "http://redump.org/datfile/psx/", System.TimeSpan.FromSeconds(45), "Sony PlayStation", true });

                // Outside initial launch, each URL gets 3 full-timeout attempts and is never circuit-broken
                calls.Should().Be(9);
            }
            finally
            {
                GameCatalogProxy.RemoteFetchRetryBaseDelay = prevDelay;
            }
        }

        [Test]
        public void should_fix_channel_f_tosec_codes_single_region_defaults_homebrew_and_slash_titles()
        {
            Subject.TryGetPlatformEntry(1041, out var channelFPlatform).Should().BeTrue();
            var channelFEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                channelFPlatform,
                "Alien Invasion (USA)",
                1978,
                "HTGDB | Channel F");
            channelFEntry.Should().NotBeNull();
            channelFEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionUsa);

            var gx4000Platform = new PlatformCatalogEntry { CatalogId = 1090, Name = "Amstrad GX4000", Slug = "gx4000" };
            var gx4000Es = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                gx4000Platform,
                "Baba's Palace (2018)(4MHz - dragon)(ES)",
                2018,
                "TOSEC");
            gx4000Es.Should().NotBeNull();
            gx4000Es.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);

            var gx4000Unreg = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                gx4000Platform,
                "Burnin' Rubber",
                1990,
                "TOSEC");
            gx4000Unreg.Should().NotBeNull();
            gx4000Unreg.RegionNumber.Should().Be(GameCatalogProxy.RegionEurope);

            var loopyPlatform = new PlatformCatalogEntry { CatalogId = 1091, Name = "Casio Loopy", Slug = "loopy" };
            var loopyEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(loopyPlatform, "Anime Land", 1995, "No-Intro");
            loopyEntry.Should().NotBeNull();
            loopyEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);

            var superGrafxPlatform = new PlatformCatalogEntry { CatalogId = 1092, Name = "NEC PC Engine SuperGrafx", Slug = "supergrafx" };
            var pdEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                superGrafxPlatform,
                "Axelay Demo SGX (PD)",
                2005,
                "HTGDB | SuperGrafx/Hacks/Axelay Demo SGX (PD).pce");
            pdEntry.Should().NotBeNull();
            pdEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionAftermarketAndHomebrew);

            var satellaviewPlatform = new PlatformCatalogEntry { CatalogId = 1004, Name = "Nintendo Satellaview", Slug = "satellaview" };
            var satEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                satellaviewPlatform,
                "Do-Re-Mi de Faa 2~! - 5/10 Gou (bad header?)",
                1997,
                "TOSEC");
            satEntry.Should().NotBeNull();
            satEntry.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);
            satEntry.Title.Should().Contain("5/10 Gou");

            var tic80Platform = new PlatformCatalogEntry { CatalogId = 1093, Name = "TIC-80", Slug = "tic80" };
            var ticEntry = GameCatalogProxy.CreateCatalogEntryFromNoIntroName(
                tic80Platform,
                "29 in 1 (Color)",
                2022,
                "TIC-80");
            ticEntry.Should().NotBeNull();
            ticEntry.RegionNumber.Should().NotBe(GameCatalogProxy.RegionRomHacks);
        }
    }
}
