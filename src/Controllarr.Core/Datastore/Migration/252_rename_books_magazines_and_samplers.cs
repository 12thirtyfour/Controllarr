using System.Collections.Generic;
using System.Data;
using System.Linq;
using Controllarr.Common.Serializer;
using Controllarr.Core.Datastore.Migration.Framework;
using Dapper;
using FluentMigrator;
using Newtonsoft.Json.Linq;

namespace Controllarr.Core.Datastore.Migration
{
    [Migration(252)]
    public class rename_books_magazines_and_samplers : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            if (!Schema.Table("Platforms").Exists())
            {
                return;
            }

            Execute.WithConnection(RenameRegion8Title);
        }

        private void RenameRegion8Title(IDbConnection conn, IDbTransaction tran)
        {
            var platformRows = conn.Query<(int Id, string Seasons)>(
                    "SELECT \"Id\", \"Seasons\" FROM \"Platforms\"",
                    transaction: tran)
                .ToList();

            var updates = new List<object>();

            foreach (var (id, seasonsJson) in platformRows)
            {
                if (string.IsNullOrWhiteSpace(seasonsJson))
                {
                    continue;
                }

                if (JArray.Parse(seasonsJson) is not JArray seasons)
                {
                    continue;
                }

                var changed = false;
                foreach (var seasonToken in seasons.OfType<JObject>())
                {
                    if ((seasonToken["seasonNumber"]?.Value<int>() ?? -1) == 8 &&
                        seasonToken["title"]?.Value<string>() != "Books, Magazines, and Samplers")
                    {
                        seasonToken["title"] = "Books, Magazines, and Samplers";
                        changed = true;
                    }
                }

                if (changed)
                {
                    updates.Add(new
                    {
                        Id = id,
                        Seasons = seasons.ToJson()
                    });
                }
            }

            if (updates.Count > 0)
            {
                conn.Execute(
                    "UPDATE \"Platforms\" SET \"Seasons\" = @Seasons WHERE \"Id\" = @Id",
                    updates,
                    transaction: tran);
            }
        }
    }
}
