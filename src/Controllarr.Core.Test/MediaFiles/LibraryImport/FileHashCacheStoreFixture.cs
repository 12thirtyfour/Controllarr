using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System.Text;
using Controllarr.Core.Datastore;
using Controllarr.Core.MediaFiles.LibraryImport;
using Dapper;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.LibraryImport
{
    [TestFixture]
    public class FileHashCacheStoreFixture
    {
        private string _tempDbPath;
        private string _connectionString;
        private Mock<IMainDatabase> _databaseMock;

        [SetUp]
        public void Setup()
        {
            _tempDbPath = Path.Combine(Path.GetTempPath(), $"controllarr_hashcache_{Guid.NewGuid():N}.db");
            _connectionString = $"Data Source={_tempDbPath};Version=3;";

            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                conn.Execute(@"
                    CREATE TABLE ""FileHashCache"" (
                        ""Id"" INTEGER PRIMARY KEY AUTOINCREMENT,
                        ""FilePath"" TEXT NOT NULL UNIQUE,
                        ""FileLength"" INTEGER NOT NULL,
                        ""LastWriteTicks"" INTEGER NOT NULL,
                        ""IncludedSha256"" INTEGER NOT NULL DEFAULT 0,
                        ""HashesJson"" TEXT NOT NULL,
                        ""UpdatedAt"" TEXT NOT NULL
                    );");
            }

            _databaseMock = new Mock<IMainDatabase>();
            _databaseMock.Setup(x => x.OpenConnection()).Returns(() =>
            {
                var conn = new SQLiteConnection(_connectionString);
                conn.Open();
                return conn;
            });

            FileHashCacheStore.ConfigureLegacyJsonPath(null);
            FileHashCacheStore.ConfigureDatabase(_databaseMock.Object);
            FileHashCacheStore.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            FileHashCacheStore.Clear();
            FileHashCacheStore.ConfigureDatabase(null);
            FileHashCacheStore.ConfigureLegacyJsonPath(null);

            SQLiteConnection.ClearAllPools();
            if (!string.IsNullOrWhiteSpace(_tempDbPath) && File.Exists(_tempDbPath))
            {
                try
                {
                    File.Delete(_tempDbPath);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void should_persist_and_reload_hashes_from_indexed_database_and_invalidate_on_mismatch()
        {
            const string romPath = @"D:\ROMs\snes\Super Metroid (USA).sfc";
            const long fileLength = 3145728;
            const long mtimeTicks = 638500000000000000;

            var inputHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CRC32"] = "d63ed5f8",
                ["MD5"] = "21f3e98df4780ee1c667b84e57d88675",
                ["SHA-1"] = "da957f0d63d14cb441d8354d5460d0178d5852c2",
                ["SHA-256"] = "12b77c4bc9c1832cee8881280ae90226550230c028a2126508d86b2496f57d39"
            };

            FileHashCacheStore.Set(romPath, fileLength, mtimeTicks, includedSha256: true, inputHashes);
            FileHashCacheStore.Flush();

            // Clear only the in-memory layer to force an indexed DB lookup
            FileHashCacheStore.ClearMemoryOnlyForTests();

            var found = FileHashCacheStore.TryGet(romPath, fileLength, mtimeTicks, requireSha256: true, out var reloaded);
            found.Should().BeTrue();
            reloaded.Should().ContainKey("CRC32").WhoseValue.Should().Be("d63ed5f8");
            reloaded.Should().ContainKey("SHA-1").WhoseValue.Should().Be("da957f0d63d14cb441d8354d5460d0178d5852c2");
            reloaded.Should().ContainKey("SHA-256").WhoseValue.Should().Be("12b77c4bc9c1832cee8881280ae90226550230c028a2126508d86b2496f57d39");

            // Mismatched size or timestamp should miss
            FileHashCacheStore.ClearMemoryOnlyForTests();
            FileHashCacheStore.TryGet(romPath, fileLength + 1, mtimeTicks, requireSha256: true, out _).Should().BeFalse();
            FileHashCacheStore.TryGet(romPath, fileLength, mtimeTicks + 1, requireSha256: true, out _).Should().BeFalse();
        }

        [Test]
        public void should_compute_expected_stream_hashes_with_rom_stream_hasher()
        {
            var payload = Encoding.ASCII.GetBytes("123456789");
            using var stream = new MemoryStream(payload);
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            RomStreamHasher.ComputeStreamHashes(stream, hashes, computeCrc32: true, computeSha256: true);

            hashes["CRC32"].Should().Be("cbf43926");
            hashes["MD5"].Should().Be("25f9e794323b453885f5181f1b624d0b");
            hashes["SHA-1"].Should().Be("f7c3bc1d808e04732adf679965ccc34ca7ae3441");
            hashes["SHA-256"].Should().Be("15e2b0d3c33891ebb0f1ef609ec419420c20e320ce94c65fbc8c3312448eb225");
        }

        [Test]
        public void should_purge_unverified_chd_entries_while_preserving_verified_chd_and_non_chd_entries()
        {
            const string unverifiedChd = "/roms/ps1/Einhander.chd";
            const string verifiedChd = "/roms/ps1/Castlevania.chd";
            const string cartRom = "/roms/snes/Super Metroid.sfc";

            FileHashCacheStore.Set(unverifiedChd, 1000, 12345, includedSha256: false, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["INNER_TRACKS_HASHED"] = "true"
            });
            FileHashCacheStore.Set(verifiedChd, 2000, 12345, includedSha256: false, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CRC32"] = "1234abcd",
                ["SHA-1"] = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                ["INNER_TRACKS_HASHED"] = "true"
            });
            FileHashCacheStore.Set(cartRom, 3000, 12345, includedSha256: true, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CRC32"] = "d63ed5f8"
            });
            FileHashCacheStore.Flush();

            FileHashCacheStore.PurgeUnverifiedChdEntries();
            FileHashCacheStore.ClearMemoryOnlyForTests();

            FileHashCacheStore.TryGet(unverifiedChd, 1000, 12345, requireSha256: false, out _).Should().BeFalse();
            FileHashCacheStore.TryGet(verifiedChd, 2000, 12345, requireSha256: false, out _).Should().BeTrue();
            FileHashCacheStore.TryGet(cartRom, 3000, 12345, requireSha256: true, out _).Should().BeTrue();
        }
    }
}
