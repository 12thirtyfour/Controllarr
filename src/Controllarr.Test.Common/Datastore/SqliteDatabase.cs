using System.IO;
using Controllarr.Core.Datastore.Migration.Framework;
using NUnit.Framework;

namespace Controllarr.Test.Common.Datastore
{
    public static class SqliteDatabase
    {
        public static string GetCachedDb(MigrationType type)
        {
            return Path.Combine(TestContext.CurrentContext.TestDirectory, $"cached_{type}.db");
        }
    }
}
