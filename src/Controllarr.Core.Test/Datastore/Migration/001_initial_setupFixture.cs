using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore.Migration;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class initial_setupFixture : MigrationTest<initial_setup>
    {
        private class TableRow
        {
            public string Name { get; set; }
        }

        [Test]
        public void should_create_baseline_main_tables_and_seed_rows()
        {
            var db = WithMigrationTestDb();
            var tables = new HashSet<string>(
                db.Query<TableRow>("SELECT name AS Name FROM sqlite_master WHERE type='table'")
                  .Select(r => r.Name));

            tables.Should().Contain(new[]
            {
                "Platforms",
                "Games",
                "RomFiles",
                "DatFiles",
                "DatEntries",
                "DelayProfiles",
                "Config",
                "History",
                "Blocklist",
                "Notifications"
            });

            tables.Should().NotContain(new[]
            {
                "Series",
                "Episodes",
                "EpisodeFiles"
            });
        }
    }
}
