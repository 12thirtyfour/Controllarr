using System;
using System.Collections.Generic;
using Controllarr.Core.Dat;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DatTests
{
    [TestFixture]
    public class DatCacheServiceFixture : DbTest<DatCacheService, DatFile>
    {
        private DatFile _datFile;
        private List<DatEntry> _datEntries;

        [SetUp]
        public void Setup()
        {
            _datFile = new DatFile
            {
                Name = "Test Dat",
                Description = "A Test Dat",
                Version = "1.0",
                Author = "Tester",
                Category = "Console",
                CreatedAt = DateTime.UtcNow
            };

            _datEntries = new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Game 1",
                    RomName = "Game 1.rom",
                    SmdbPath = "1 USA/Game 1.rom",
                    Size = 1024,
                    Crc32 = "crc1",
                    Md5 = "md51",
                    Sha1 = "sha11",
                    Sha256 = "sha2561",
                    Region = "USA",
                    Status = "verified"
                },
                new DatEntry
                {
                    GameName = "Game 2",
                    RomName = "Game 2.rom",
                    Size = 2048,
                    Crc32 = "crc2",
                    Md5 = "md52",
                    Sha1 = "sha12",
                    Sha256 = "sha2562"
                }
            };
        }

        [Test]
        public void Should_insert_dat_file_and_entries()
        {
            var result = Subject.Insert(_datFile, _datEntries);

            result.Id.Should().BeGreaterThan(0);
            _datEntries[0].DatFileId.Should().Be(result.Id);
            _datEntries[1].DatFileId.Should().Be(result.Id);
        }

        [Test]
        public void Should_find_by_crc32()
        {
            Subject.Insert(_datFile, _datEntries);

            var entry = Subject.FindByCrc32("CRC1");

            entry.Should().NotBeNull();
            entry.GameName.Should().Be("Game 1");
        }

        [Test]
        public void Should_find_by_sha1()
        {
            Subject.Insert(_datFile, _datEntries);

            var entry = Subject.FindBySha1("SHA12");

            entry.Should().NotBeNull();
            entry.GameName.Should().Be("Game 2");
        }

        [Test]
        public void Should_find_by_md5()
        {
            Subject.Insert(_datFile, _datEntries);

            var entry = Subject.FindByMd5("MD51");

            entry.Should().NotBeNull();
            entry.GameName.Should().Be("Game 1");
        }

        [Test]
        public void Should_find_by_sha256_and_preserve_smdb_path()
        {
            Subject.Insert(_datFile, _datEntries);

            var entry = Subject.FindBySha256("SHA2561");

            entry.Should().NotBeNull();
            entry.GameName.Should().Be("Game 1");
            entry.SmdbPath.Should().Be("1 USA/Game 1.rom");
        }

        [Test]
        public void Should_return_null_when_hash_not_found()
        {
            Subject.Insert(_datFile, _datEntries);

            Subject.FindByCrc32("invalid").Should().BeNull();
            Subject.FindBySha1("invalid").Should().BeNull();
            Subject.FindByMd5("invalid").Should().BeNull();
            Subject.FindBySha256("invalid").Should().BeNull();
        }

        [Test]
        public void Should_replace_existing_dat_file_on_update_without_duplicating_rows()
        {
            _datFile.Description = "snes";
            Subject.Insert(_datFile, _datEntries);

            var updatedEntries = new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Chrono Trigger (USA)",
                    RomName = "Chrono Trigger (USA).sfc",
                    Crc32 = "b19ed489"
                }
            };

            Subject.Insert(_datFile, updatedEntries);

            Subject.GetAllDatFiles().Should().HaveCount(1);
            var platformEntries = Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System");
            platformEntries.Should().HaveCount(1);
            platformEntries[0].GameName.Should().Be("Chrono Trigger (USA)");
            Subject.FindByCrc32("crc1").Should().BeNull();
            Subject.FindByCrc32("b19ed489").Should().NotBeNull();
        }

        [Test]
        public void Should_not_return_snes_entries_when_querying_nes_platform()
        {
            var snesDatFile = new DatFile
            {
                Name = "Nintendo - Super Nintendo Entertainment System (SmokeMonster SMDB)",
                Description = "snes"
            };

            var snesEntries = new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Super Mario World (USA)",
                    RomName = "Super Mario World (USA).sfc",
                    Crc32 = "b19ed489"
                }
            };

            Subject.Insert(snesDatFile, snesEntries);

            var nesEntries = Subject.GetEntriesForPlatform("nes", "Nintendo Entertainment System", "Nintendo - Nintendo Entertainment System");
            nesEntries.Should().BeEmpty();

            var queriedSnesEntries = Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System", "Nintendo - Super Nintendo Entertainment System");
            queriedSnesEntries.Should().HaveCount(1);
            queriedSnesEntries[0].GameName.Should().Be("Super Mario World (USA)");
        }

        [Test]
        public void Should_prefer_strongest_hash_tier_and_matching_platform_without_limit_truncation()
        {
            var nesDat = new DatFile
            {
                Name = "Nintendo - Nintendo Entertainment System",
                Description = "nes"
            };
            var snesDat = new DatFile
            {
                Name = "Nintendo - Super Nintendo Entertainment System",
                Description = "snes"
            };

            var nesEntries = new List<DatEntry>();
            for (var i = 0; i < 30; i++)
            {
                nesEntries.Add(new DatEntry
                {
                    GameName = $"Noise Game {i}",
                    RomName = $"Noise Game {i}.nes",
                    Crc32 = "deadbeef",
                    Md5 = $"noise_md5_{i}",
                    Sha1 = $"noise_sha1_{i}",
                    Sha256 = $"noise_sha256_{i}"
                });
            }

            nesEntries.Add(new DatEntry
            {
                GameName = "Exact Strong Hash NES",
                RomName = "Exact Strong Hash NES.nes",
                Crc32 = "deadbeef",
                Md5 = "target_md5",
                Sha1 = "target_sha1",
                Sha256 = "target_sha256"
            });

            var snesEntries = new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Exact Strong Hash SNES",
                    RomName = "Exact Strong Hash SNES.sfc",
                    Crc32 = "deadbeef",
                    Md5 = "target_md5",
                    Sha1 = "target_sha1",
                    Sha256 = "target_sha256"
                }
            };

            Subject.Insert(nesDat, nesEntries);
            Subject.Insert(snesDat, snesEntries);

            var match = Subject.FindBestMatch(
                crc32: "deadbeef",
                md5: "target_md5",
                sha1: "target_sha1",
                sha256: "target_sha256",
                platformSlug: "snes",
                platformName: "Super Nintendo Entertainment System");

            match.Should().NotBeNull();
            match.GameName.Should().Be("Exact Strong Hash SNES");
        }

        [Test]
        public void Should_deduplicate_and_merge_hashes_across_sources_for_same_platform()
        {
            var noIntroDat = new DatFile
            {
                Name = "Super Nintendo Entertainment System (No-Intro)",
                Description = "snes",
                Category = "No-Intro"
            };

            var smdbDat = new DatFile
            {
                Name = "Super Nintendo Entertainment System (SmokeMonster SMDB)",
                Description = "snes",
                Category = "SmokeMonster SMDB"
            };

            Subject.Insert(noIntroDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Super Mario World (USA)",
                    RomName = "Super Mario World (USA).sfc",
                    Size = 524288,
                    Crc32 = "B19ED489",
                    Md5 = "CDB36225DD1E7C4F22CDE6924DD79669",
                    Sha1 = "6B47BB75D16514B6A476AA0C73A683A2A4C18765"
                }
            });

            Subject.Insert(smdbDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Super Mario World (USA)",
                    RomName = "Super Mario World (USA).sfc",
                    SmdbPath = "1 US/Super Mario World (USA).sfc",
                    Sha256 = "AABBCCDD11223344AABBCCDD11223344AABBCCDD11223344AABBCCDD11223344",
                    Sha1 = "6b47bb75d16514b6a476aa0c73a683a2a4c18765"
                },
                new DatEntry
                {
                    GameName = "SMDB Exclusive Hack (USA)",
                    RomName = "SMDB Exclusive Hack (USA).sfc",
                    SmdbPath = "4 Hacks/SMDB Exclusive Hack (USA).sfc",
                    Sha256 = "1111222233334444111122223333444411112222333344441111222233334444",
                    Sha1 = "0000111122223333444455556666777788889999"
                }
            });

            var snesEntries = Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System");
            snesEntries.Should().HaveCount(2);

            var mario = snesEntries.Find(e => e.GameName == "Super Mario World (USA)");
            mario.Should().NotBeNull();
            mario.Crc32.Should().Be("b19ed489");
            mario.Md5.Should().Be("cdb36225dd1e7c4f22cde6924dd79669");
            mario.Sha1.Should().Be("6b47bb75d16514b6a476aa0c73a683a2a4c18765");
            mario.Sha256.Should().Be("aabbccdd11223344aabbccdd11223344aabbccdd11223344aabbccdd11223344");
            mario.SmdbPath.Should().Be("1 US/Super Mario World (USA).sfc");
        }

        [Test]
        public void Should_deduplicate_and_merge_within_single_insert_batch()
        {
            var dat = new DatFile
            {
                Name = "Super Nintendo Entertainment System (Combined)",
                Description = "snes"
            };

            Subject.Insert(dat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Chrono Trigger (USA)",
                    RomName = "Chrono Trigger (USA).sfc",
                    Crc32 = "2D206BF7",
                    Sha1 = "AAAA111122223333444455556666777788889999"
                },
                new DatEntry
                {
                    GameName = "Chrono Trigger (USA) Alt",
                    RomName = "Chrono Trigger (USA) Alt.sfc",
                    Md5 = "BBBB1111222233334444555566667777",
                    Sha1 = "aaaa111122223333444455556666777788889999",
                    Sha256 = "CCCC111122223333444455556666777788889999000011112222333344445555"
                }
            });

            var snesEntries = Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System");
            snesEntries.Should().ContainSingle();
            snesEntries[0].Crc32.Should().Be("2d206bf7");
            snesEntries[0].Md5.Should().Be("bbbb1111222233334444555566667777");
            snesEntries[0].Sha256.Should().Be("cccc111122223333444455556666777788889999000011112222333344445555");
        }

        [Test]
        public void Should_not_match_addon_dat_files_when_querying_parent_platform()
        {
            var jaguarCdDat = new DatFile
            {
                Name = "Atari - Jaguar CD (Redump)",
                Description = "Atari - Jaguar CD"
            };

            var jaguarDat = new DatFile
            {
                Name = "Atari - Jaguar (No-Intro)",
                Description = "Atari - Jaguar"
            };

            Subject.Insert(jaguarCdDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Battlemorph (USA)",
                    RomName = "Battlemorph (USA).chd",
                    Crc32 = "aaaa1111"
                }
            });

            Subject.Insert(jaguarDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Tempest 2000 (USA)",
                    RomName = "Tempest 2000 (USA).j64",
                    Crc32 = "bbbb2222"
                }
            });

            var jaguarEntries = Subject.GetEntriesForPlatform("jaguar", "Atari Jaguar", "Atari - Jaguar");
            jaguarEntries.Should().ContainSingle();
            jaguarEntries[0].GameName.Should().Be("Tempest 2000 (USA)");

            var jaguarCdEntries = Subject.GetEntriesForPlatform("jaguarcd", "Atari Jaguar CD", "Atari - Jaguar CD");
            jaguarCdEntries.Should().ContainSingle();
            jaguarCdEntries[0].GameName.Should().Be("Battlemorph (USA)");
        }

        [Test]
        public void Should_match_handheld_electronic_game_dat_for_gameandwatch_via_platform_alias()
        {
            var gnwDat = new DatFile
            {
                Name = "Handheld Electronic Game.dat",
                Description = "Handheld Electronic Game",
                Category = "Libretro DAT"
            };

            Subject.Insert(gnwDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Oil Panic (Multi Screen)",
                    RomName = "Oil Panic (Multi Screen).mgw",
                    Crc32 = "31c288c9",
                    Sha1 = "4bfd0fba94a9927cefc925db8196b063c5dd9b19"
                }
            });

            var entries = Subject.GetEntriesForPlatform("gameandwatch", "Nintendo Game & Watch");
            entries.Should().ContainSingle();
            entries[0].GameName.Should().Be("Oil Panic (Multi Screen)");
        }

        [Test]
        public void Should_match_htgdb_flash_cart_smdb_names_to_respective_platforms_without_cross_bleed()
        {
            Subject.Insert(
                new DatFile
                {
                    Name = "Super EverDrive & SD2SNES SMDB",
                    Description = "Hardware Target Game Database (SMDB)",
                    Category = "SMDB"
                },
                new List<DatEntry>
                {
                    new DatEntry { GameName = "Chrono Trigger (USA)", RomName = "Chrono Trigger (USA).sfc", Crc32 = "2d206bf7" }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "Turbo EverDrive & Super SD System 3 SMDB",
                    Description = "Hardware Target Game Database (SMDB)",
                    Category = "SMDB"
                },
                new List<DatEntry>
                {
                    new DatEntry { GameName = "Bonk's Adventure (USA)", RomName = "Bonk's Adventure (USA).pce", Crc32 = "11223344" }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "EverDrive N8 & PowerPak SMDB",
                    Description = "Hardware Target Game Database (SMDB)",
                    Category = "SMDB"
                },
                new List<DatEntry>
                {
                    new DatEntry { GameName = "Super Mario Bros. (World)", RomName = "Super Mario Bros. (World).nes", Crc32 = "d445f698" }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "Mega EverDrive SMDB",
                    Description = "Hardware Target Game Database (SMDB)",
                    Category = "SMDB"
                },
                new List<DatEntry>
                {
                    new DatEntry { GameName = "Sonic The Hedgehog (USA, Europe)", RomName = "Sonic The Hedgehog (USA, Europe).md", Crc32 = "f9394e97" }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "EverDrive 64 & 64drive SMDB",
                    Description = "Hardware Target Game Database (SMDB)",
                    Category = "SMDB"
                },
                new List<DatEntry>
                {
                    new DatEntry { GameName = "Super Mario 64 (USA)", RomName = "Super Mario 64 (USA).z64", Crc32 = "635a2bff" }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "NGPC RetroHQ SMDB",
                    Description = "Hardware Target Game Database (SMDB)",
                    Category = "SMDB"
                },
                new List<DatEntry>
                {
                    new DatEntry { GameName = "Metal Slug - 1st Mission (World)", RomName = "Metal Slug - 1st Mission (World).ngc", Crc32 = "e2a9e04f" }
                });

            Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System").Should().ContainSingle(e => e.GameName == "Chrono Trigger (USA)");
            Subject.GetEntriesForPlatform("tg16", "NEC TurboGrafx-16").Should().ContainSingle(e => e.GameName == "Bonk's Adventure (USA)");
            Subject.GetEntriesForPlatform("nes", "Nintendo Entertainment System").Should().ContainSingle(e => e.GameName == "Super Mario Bros. (World)");
            Subject.GetEntriesForPlatform("genesis", "Sega Genesis").Should().ContainSingle(e => e.GameName == "Sonic The Hedgehog (USA, Europe)");
            Subject.GetEntriesForPlatform("n64", "Nintendo 64").Should().ContainSingle(e => e.GameName == "Super Mario 64 (USA)");
            Subject.GetEntriesForPlatform("ngpc", "SNK Neo Geo Pocket Color").Should().ContainSingle(e => e.GameName == "Metal Slug - 1st Mission (World)");
        }

        [Test]
        public void Should_aggregate_entry_hash_stats_per_dat_file_and_search_by_name_or_hash()
        {
            var ps1Dat = Subject.Insert(
                new DatFile
                {
                    Name = "Sony - PlayStation (Redump)",
                    Description = "ps1",
                    Category = "Redump"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Metal Gear Solid (USA) (Disc 1)",
                        RomName = "Metal Gear Solid (USA) (Disc 1) (Track 1).bin",
                        Crc32 = "a1b2c3d4",
                        Md5 = "11112222333344445555666677778888",
                        Sha1 = "aaaa111122223333444455556666777788889999",
                        ChdSha1 = "cccc111122223333444455556666777788889999"
                    },
                    new DatEntry
                    {
                        GameName = "Zero Placeholder CRC Game (USA)",
                        RomName = "Zero Placeholder CRC Game (USA).bin",
                        Crc32 = "00000000",
                        Sha1 = "bbbb111122223333444455556666777788889999"
                    }
                });

            var stats = Subject.GetDatFileEntryStats();
            var ps1Stats = stats.Find(s => s.DatFileId == ps1Dat.Id);
            ps1Stats.Should().NotBeNull();
            ps1Stats.TotalEntries.Should().Be(2);
            ps1Stats.Crc32Count.Should().Be(1);
            ps1Stats.Md5Count.Should().Be(1);
            ps1Stats.Sha1Count.Should().Be(2);
            ps1Stats.Sha256Count.Should().Be(0);
            ps1Stats.ChdSha1Count.Should().Be(1);

            var allEntries = Subject.SearchEntriesForDatFiles(new[] { ps1Dat.Id }, null, 25);
            allEntries.Should().HaveCount(2);

            var hashFiltered = Subject.SearchEntriesForDatFiles(new[] { ps1Dat.Id }, "cccc11112222", 25);
            hashFiltered.Should().ContainSingle(e => e.GameName == "Metal Gear Solid (USA) (Disc 1)");

            var nameFiltered = Subject.SearchEntriesForDatFiles(new[] { ps1Dat.Id }, "Zero Placeholder", 25);
            nameFiltered.Should().ContainSingle(e => e.GameName == "Zero Placeholder CRC Game (USA)");
        }

        [Test]
        public void Should_persist_dat_file_when_all_entries_merge_and_should_prune_redundant_dats()
        {
            Subject.Insert(
                new DatFile
                {
                    Name = "Nintendo - Nintendo Entertainment System (No-Intro)",
                    Description = "nes",
                    Category = "No-Intro"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Super Mario Bros. (World)",
                        RomName = "Super Mario Bros. (World).nes",
                        Crc32 = "d445f698",
                        Sha1 = "ea343f4e445a9050d4b4fbac2c77d0693b1d0922"
                    }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "Nintendo - Nintendo Entertainment System (Libretro DAT)",
                    Description = "nes",
                    Category = "Libretro DAT"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Super Mario Bros. (World)",
                        RomName = "Super Mario Bros. (World).nes",
                        Crc32 = "d445f698",
                        Md5 = "811b027eaf99c2def7b933c5208636de",
                        Sha1 = "ea343f4e445a9050d4b4fbac2c77d0693b1d0922"
                    }
                });

            var filesAfterMerge = Subject.GetAllDatFiles();
            filesAfterMerge.Should().ContainSingle(f => f.Category == "No-Intro");
            filesAfterMerge.Should().ContainSingle(f => f.Category == "Libretro DAT" && !string.IsNullOrWhiteSpace(f.ContentHash));

            var mergedEntries = Subject.GetEntriesForPlatform("nes", "Nintendo Entertainment System");
            mergedEntries.Should().ContainSingle();
            mergedEntries[0].Md5.Should().Be("811b027eaf99c2def7b933c5208636de");

            Subject.Insert(
                new DatFile
                {
                    Name = "Nintendo - Nintendo DS (No-Intro (Decrypted))",
                    Description = "nds",
                    Category = "No-Intro (Decrypted)"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Mario Kart DS (USA)",
                        RomName = "Mario Kart DS (USA).nds",
                        Crc32 = "12345678"
                    }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "Nintendo DS (GameTDB)",
                    Description = "nds",
                    Category = "GameTDB"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Mario Kart DS (USA)",
                        RomName = "Mario Kart DS (USA).nds",
                        Crc32 = "99999999"
                    }
                });

            var pruned = Subject.PruneRedundantDatFilesForPlatform("nds", removeRetiredGameTdb: true);
            pruned.Should().Be(1);
            Subject.GetAllDatFiles().Should().NotContain(f => f.Category == "GameTDB");
        }

        [Test]
        public void Should_deduplicate_and_merge_across_multiple_dats_in_single_insert_batch()
        {
            var noIntroDat = new DatFile
            {
                Name = "Super Nintendo Entertainment System (No-Intro)",
                Description = "snes",
                Category = "No-Intro"
            };

            var smdbDat = new DatFile
            {
                Name = "Super Nintendo Entertainment System (HTGDB SMDB)",
                Description = "snes",
                Category = "HTGDB SMDB"
            };

            var batch = new List<(DatFile, List<DatEntry>)>
            {
                (
                    noIntroDat,
                    new List<DatEntry>
                    {
                        new DatEntry
                        {
                            GameName = "Super Mario World (USA)",
                            RomName = "Super Mario World (USA).sfc",
                            Size = 524288,
                            Crc32 = "B19ED489",
                            Md5 = "CDB36225DD1E7C4F22CDE6924DD79669",
                            Sha1 = "6B47BB75D16514B6A476AA0C73A683A2A4C18765"
                        }
                    }),
                (
                    smdbDat,
                    new List<DatEntry>
                    {
                        new DatEntry
                        {
                            GameName = "Super Mario World (USA)",
                            RomName = "Super Mario World (USA).sfc",
                            SmdbPath = "1 US/Super Mario World (USA).sfc",
                            Sha256 = "AABBCCDD11223344AABBCCDD11223344AABBCCDD11223344AABBCCDD11223344",
                            Sha1 = "6b47bb75d16514b6a476aa0c73a683a2a4c18765"
                        },
                        new DatEntry
                        {
                            GameName = "Batch Exclusive (USA)",
                            RomName = "Batch Exclusive (USA).sfc",
                            Sha1 = "0000111122223333444455556666777788889999"
                        }
                    })
            };

            var resultFiles = Subject.InsertBatch(batch);

            resultFiles.Should().HaveCount(2);
            var snesEntries = Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System");
            snesEntries.Should().HaveCount(2);

            var mario = snesEntries.Find(e => e.GameName == "Super Mario World (USA)");
            mario.Should().NotBeNull();
            mario.Crc32.Should().Be("b19ed489");
            mario.Sha256.Should().Be("aabbccdd11223344aabbccdd11223344aabbccdd11223344aabbccdd11223344");
            mario.SmdbPath.Should().Be("1 US/Super Mario World (USA).sfc");

            Mocker.GetMock<Controllarr.Core.Messaging.Events.IEventAggregator>()
                .Verify(v => v.PublishEvent(Moq.It.IsAny<Controllarr.Core.Dat.Events.DatDatabaseUpdatedEvent>()), Moq.Times.Once());
        }

        [Test]
        public void Should_skip_reinsertion_when_content_hash_is_unchanged()
        {
            _datFile.Description = "snes";
            var firstInsert = Subject.Insert(_datFile, _datEntries);
            var originalFileId = firstInsert.Id;
            var originalEntryIds = Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System")
                .ConvertAll(e => e.Id);

            firstInsert.ContentHash.Should().NotBeNullOrWhiteSpace();
            originalEntryIds.Should().HaveCount(2);

            var duplicateDatFile = new DatFile
            {
                Name = _datFile.Name,
                Description = _datFile.Description,
                Version = _datFile.Version,
                Author = _datFile.Author,
                Category = _datFile.Category,
                CreatedAt = DateTime.UtcNow
            };

            var secondInsert = Subject.Insert(duplicateDatFile, _datEntries);
            var afterEntryIds = Subject.GetEntriesForPlatform("snes", "Super Nintendo Entertainment System")
                .ConvertAll(e => e.Id);

            secondInsert.Id.Should().Be(originalFileId);
            afterEntryIds.Should().BeEquivalentTo(originalEntryIds);
            Mocker.GetMock<Controllarr.Core.Messaging.Events.IEventAggregator>()
                .Verify(v => v.PublishEvent(Moq.It.IsAny<Controllarr.Core.Dat.Events.DatDatabaseUpdatedEvent>()), Moq.Times.Once());
        }

        [Test]
        public void Should_reinsert_when_dat_entries_change()
        {
            _datFile.Description = "snes";
            var firstInsert = Subject.Insert(_datFile, _datEntries);
            var originalHash = firstInsert.ContentHash;

            var updatedEntries = new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Game 1",
                    RomName = "Game 1 (Rev 1).rom",
                    SmdbPath = "1 USA/Game 1 (Rev 1).rom",
                    Size = 1024,
                    Crc32 = "crc999",
                    Region = "USA"
                }
            };

            var secondFile = new DatFile
            {
                Name = _datFile.Name,
                Description = _datFile.Description,
                Version = _datFile.Version,
                Author = _datFile.Author,
                Category = _datFile.Category,
                CreatedAt = DateTime.UtcNow
            };

            var secondInsert = Subject.Insert(secondFile, updatedEntries);

            secondInsert.ContentHash.Should().NotBeNullOrWhiteSpace();
            secondInsert.ContentHash.Should().NotBe(originalHash);
            Subject.FindByCrc32("crc999").Should().NotBeNull();
            Subject.FindByCrc32("crc1").Should().BeNull();
        }

        [Test]
        public void Should_prefer_addon_platform_over_parent_when_hash_exists_in_both()
        {
            var n64Dat = new DatFile
            {
                Name = "Nintendo - Nintendo 64 (SmokeMonster SMDB)",
                Description = "n64",
                Category = "SmokeMonster SMDB"
            };

            var ddDat = new DatFile
            {
                Name = "Nintendo - Nintendo 64DD (SmokeMonster SMDB)",
                Description = "64dd",
                Category = "SmokeMonster SMDB"
            };

            Subject.Insert(n64Dat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Doshin The Giant 1 (J) v1.1 Zoinkity",
                    RomName = "Doshin The Giant 1 (J) v1.1 Zoinkity.z64",
                    Crc32 = "001c8a73",
                    Sha1 = "e039a74d4e6b99e245affa702cb6570b8c8133d6"
                }
            });

            Subject.Insert(ddDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Doshin The Giant 1 (J) v1.1 Zoinkity",
                    RomName = "Doshin The Giant 1 (J) v1.1 Zoinkity.z64",
                    Crc32 = "001c8a73",
                    Sha1 = "e039a74d4e6b99e245affa702cb6570b8c8133d6"
                }
            });

            Subject.FindPlatformByHash("001c8a73", "e039a74d4e6b99e245affa702cb6570b8c8133d6", preferredPlatformSlug: "64dd")?.PlatformSlug.Should().Be("64dd");
            Subject.FindPlatformByHash("001c8a73", "e039a74d4e6b99e245affa702cb6570b8c8133d6", preferredPlatformSlug: "n64")?.PlatformSlug.Should().Be("64dd");
            Subject.FindPlatformByHash("001c8a73", "e039a74d4e6b99e245affa702cb6570b8c8133d6")?.PlatformSlug.Should().Be("64dd");

            var snesDat = new DatFile
            {
                Name = "Super Nintendo Entertainment System (TOSEC)",
                Description = "snes",
                Category = "TOSEC"
            };

            var bsDat = new DatFile
            {
                Name = "Nintendo - Satellaview (SmokeMonster SMDB)",
                Description = "satellaview",
                Category = "SmokeMonster SMDB"
            };

            Subject.Insert(snesDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "BS Zelda (Japan)",
                    RomName = "BS Zelda (Japan).bs",
                    Crc32 = "bs112233",
                    Sha1 = "bs1122334455667788990011223344556677889900"
                }
            });

            Subject.Insert(bsDat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "BS Zelda (Japan)",
                    RomName = "BS Zelda (Japan).bs",
                    Crc32 = "bs112233",
                    Sha1 = "bs1122334455667788990011223344556677889900"
                }
            });

            Subject.FindPlatformByHash("bs112233", "bs1122334455667788990011223344556677889900", preferredPlatformSlug: "satellaview")?.PlatformSlug.Should().Be("satellaview");
            Subject.FindPlatformByHash("bs112233", "bs1122334455667788990011223344556677889900", preferredPlatformSlug: "snes")?.PlatformSlug.Should().Be("satellaview");
        }

        [Test]
        public void Should_prefer_current_platform_when_hash_matches_unrelated_platforms()
        {
            var p1Dat = new DatFile
            {
                Name = "Game Boy (No-Intro)",
                Description = "gb",
                Category = "No-Intro"
            };

            var p2Dat = new DatFile
            {
                Name = "Game Boy Color (No-Intro)",
                Description = "gbc",
                Category = "No-Intro"
            };

            Subject.Insert(p1Dat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Shared Cart (USA)",
                    RomName = "Shared Cart (USA).gb",
                    Crc32 = "abcd1234",
                    Sha1 = "abcd1234abcd1234abcd1234abcd1234abcd1234"
                }
            });

            Subject.Insert(p2Dat, new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Shared Cart (USA)",
                    RomName = "Shared Cart (USA).gbc",
                    Crc32 = "abcd1234",
                    Sha1 = "abcd1234abcd1234abcd1234abcd1234abcd1234"
                }
            });

            Subject.FindPlatformByHash("abcd1234", "abcd1234abcd1234abcd1234abcd1234abcd1234", preferredPlatformSlug: "gbc")?.PlatformSlug.Should().Be("gbc");
            Subject.FindPlatformByHash("abcd1234", "abcd1234abcd1234abcd1234abcd1234abcd1234", preferredPlatformSlug: "gb")?.PlatformSlug.Should().Be("gb");
        }

        [Test]
        public void Should_route_monochrome_ws_rom_to_ws_instead_of_wonderswan_color_smdb()
        {
            Subject.Insert(
                new DatFile
                {
                    Name = "WonderSwan Color (SmokeMonster SMDB)",
                    Description = "wonderswan",
                    Category = "SMDB"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Anchorz Field (Japan)",
                        RomName = "Anchorz Field (Japan).ws",
                        SmdbPath = "1 WonderSwan/Anchorz Field (Japan).ws",
                        Crc32 = "425eb893",
                        Sha1 = "06447c248afce04c4f4a1c3b5f7a4ab6f383c94b"
                    }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "Bandai - WonderSwan (No-Intro)",
                    Description = "ws",
                    Category = "No-Intro"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Anchorz Field (Japan)",
                        RomName = "Anchorz Field (Japan).ws",
                        Crc32 = "425eb893",
                        Sha1 = "06447c248afce04c4f4a1c3b5f7a4ab6f383c94b"
                    }
                });

            Subject.FindPlatformByHash("425eb893", "06447c248afce04c4f4a1c3b5f7a4ab6f383c94b")?.PlatformSlug.Should().Be("ws");
            Subject.FindPlatformByHash("425eb893", "06447c248afce04c4f4a1c3b5f7a4ab6f383c94b", preferredPlatformSlug: "wonderswan")?.PlatformSlug.Should().Be("ws");
        }

        [Test]
        public void Should_exclude_and_prune_retired_cross_platform_dats_including_wonderswan_in_wsc()
        {
            Subject.Insert(
                new DatFile
                {
                    Name = "Bandai - WonderSwan Color (No-Intro WonderSwan)",
                    Description = "wonderswan",
                    Category = "No-Intro WonderSwan"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "GunPey (Japan)",
                        RomName = "GunPey (Japan).ws",
                        Crc32 = "a1b2c3d4",
                        Sha1 = "1111111111111111111111111111111111111111"
                    }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "Bandai - WonderSwan Color (No-Intro)",
                    Description = "wonderswan",
                    Category = "No-Intro"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "Final Fantasy (Japan)",
                        RomName = "Final Fantasy (Japan).wsc",
                        Crc32 = "deadbeef",
                        Sha1 = "2222222222222222222222222222222222222222"
                    }
                });

            Subject.Insert(
                new DatFile
                {
                    Name = "Bandai WonderSwan (No-Intro)",
                    Description = "ws",
                    Category = "No-Intro"
                },
                new List<DatEntry>
                {
                    new DatEntry
                    {
                        GameName = "GunPey (Japan)",
                        RomName = "GunPey (Japan).ws",
                        Crc32 = "a1b2c3d4",
                        Sha1 = "1111111111111111111111111111111111111111"
                    }
                });

            var wscFiles = Subject.GetDatFilesForPlatform("wonderswan");
            wscFiles.Should().ContainSingle(d => d.Name == "Bandai - WonderSwan Color (No-Intro)");
            wscFiles.Should().NotContain(d => d.Name == "Bandai - WonderSwan Color (No-Intro WonderSwan)");

            Subject.FindPlatformByHash("a1b2c3d4", "1111111111111111111111111111111111111111", preferredPlatformSlug: "wonderswan")?.PlatformSlug.Should().Be("ws");

            var pruned = Subject.PruneRetiredCrossPlatformDatFiles();
            pruned.Should().Be(1);

            var remaining = Subject.GetAllDatFiles();
            remaining.Should().HaveCount(2);
            remaining.Should().Contain(d => d.Name == "Bandai - WonderSwan Color (No-Intro)");
            remaining.Should().Contain(d => d.Name == "Bandai WonderSwan (No-Intro)");
        }

        [Test]
        public void Should_normalize_legacy_smokemonster_smdb_labels_to_htgdb()
        {
            Subject.Insert(
                new DatFile
                {
                    Name = "Nintendo - Super Nintendo (SmokeMonster SMDB)",
                    Description = "snes",
                    Category = "SmokeMonster SMDB"
                },
                new List<DatEntry> { new DatEntry { GameName = "Chrono Trigger (USA)", Crc32 = "11111111" } });

            Subject.Insert(
                new DatFile
                {
                    Name = "Bandai - WonderSwan (SmokeMonster SMDB)",
                    Description = "ws",
                    Category = "SmokeMonster SMDB"
                },
                new List<DatEntry> { new DatEntry { GameName = "GunPey (Japan)", Crc32 = "22222222" } });

            Subject.Insert(
                new DatFile
                {
                    Name = "Bandai - WonderSwan (HTGDB)",
                    Description = "ws",
                    Category = "HTGDB"
                },
                new List<DatEntry> { new DatEntry { GameName = "GunPey (Japan)", Crc32 = "22222222" } });

            Subject.Insert(
                new DatFile
                {
                    Name = "Nintendo - Game Boy (HTGDB Upload)",
                    Description = "gb",
                    Category = "SMDB"
                },
                new List<DatEntry> { new DatEntry { GameName = "Tetris (World)", Crc32 = "33333333" } });

            var changed = Subject.NormalizeLegacyHtgdbDatLabels();
            changed.Should().Be(3);

            var all = Subject.GetAllDatFiles();
            all.Should().HaveCount(3);
            all.Should().Contain(d => d.Name == "Nintendo - Super Nintendo (HTGDB)" && d.Category == "HTGDB");
            all.Should().Contain(d => d.Name == "Bandai - WonderSwan (HTGDB)" && d.Category == "HTGDB");
            all.Should().Contain(d => d.Name == "Nintendo - Game Boy (HTGDB Upload)" && d.Category == "HTGDB");
            all.Should().NotContain(d => d.Category == "SmokeMonster SMDB" || d.Category == "SMDB");
        }

        [Test]
        public void Should_keep_switch_nswdb_and_retire_switch_eshop_nswdb_on_switch_platform()
        {
            var retailNswdb = new DatFile
            {
                Name = "Nintendo Switch (NSWDB)",
                Description = "switch",
                Category = "NSWDB"
            };
            var eshopNswdb = new DatFile
            {
                Name = "Nintendo Switch eShop (NSWDB)",
                Description = "switcheshop",
                Category = "NSWDB"
            };

            DatCacheService.IsRetiredCrossPlatformDatFile("switch", retailNswdb).Should().BeFalse();
            DatCacheService.IsRetiredCrossPlatformDatFile("switch", eshopNswdb).Should().BeTrue();
        }

        [Test]
        public void Should_persist_dat_file_and_content_hash_when_all_entries_deduplicate_into_sibling_dat()
        {
            var primaryDat = new DatFile
            {
                Name = "Nintendo - Super Nintendo (No-Intro)",
                Description = "snes",
                Category = "No-Intro"
            };
            var sharedEntries = new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Super Mario World (USA)",
                    RomName = "Super Mario World (USA).sfc",
                    Size = 524288,
                    Crc32 = "b19ed489",
                    Sha1 = "6b47bb75d16514b6a476aa0c73a683a2a4c18765"
                }
            };

            Subject.Insert(primaryDat, sharedEntries);

            var siblingDat = new DatFile
            {
                Name = "Nintendo - Super Nintendo (HTGDB)",
                Description = "snes",
                Category = "HTGDB"
            };
            var duplicateEntries = new List<DatEntry>
            {
                new DatEntry
                {
                    GameName = "Super Mario World (USA)",
                    RomName = "Super Mario World (USA).sfc",
                    SmdbPath = "1 US/Super Mario World (USA).sfc",
                    Size = 524288,
                    Crc32 = "b19ed489",
                    Sha1 = "6b47bb75d16514b6a476aa0c73a683a2a4c18765"
                }
            };

            var insertedSibling = Subject.Insert(siblingDat, duplicateEntries);

            insertedSibling.Id.Should().BeGreaterThan(0);
            insertedSibling.ContentHash.Should().NotBeNullOrWhiteSpace();
            Subject.GetAllDatFiles().Should().Contain(d => d.Name == siblingDat.Name && d.Id == insertedSibling.Id);

            var reinsertedSibling = Subject.Insert(
                new DatFile
                {
                    Name = siblingDat.Name,
                    Description = siblingDat.Description,
                    Category = siblingDat.Category
                },
                duplicateEntries);

            reinsertedSibling.Id.Should().Be(insertedSibling.Id);
        }
    }
}
