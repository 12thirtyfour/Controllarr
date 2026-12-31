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
    [Migration(157)]
    public class email_multiple_addresses : ControllarrMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Execute.WithConnection(ChangeEmailAddressType);
        }

        private void ChangeEmailAddressType(IDbConnection conn, IDbTransaction tran)
        {
            var updatedEmails = new List<object>();
            using (var getEmailCmd = conn.CreateCommand())
            {
                getEmailCmd.Transaction = tran;
                getEmailCmd.CommandText = "SELECT \"Id\", \"Settings\" FROM \"Notifications\" WHERE \"Implementation\" = 'Email'";

                using (var reader = getEmailCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var id = reader.GetInt32(0);
                        var settings = Json.Deserialize<JObject>(reader.GetString(1));

                        // "To" was changed from string to array
                        settings["to"] = new JArray(settings["to"].ToObject<string>().Split(',').Select(v => v.Trim()).ToArray());

                        updatedEmails.Add(new
                        {
                            Settings = settings.ToJson(),
                            Id = id
                        });
                    }
                }
            }

            var updateSql = $"UPDATE \"Notifications\" SET \"Settings\" = @Settings WHERE \"Id\" = @Id";
            conn.Execute(updateSql, updatedEmails, transaction: tran);
        }
    }
}
