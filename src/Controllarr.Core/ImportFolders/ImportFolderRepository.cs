using Controllarr.Core.Datastore;
using Controllarr.Core.Messaging.Events;

namespace Controllarr.Core.ImportFolders
{
    public interface IImportFolderRepository : IBasicRepository<ImportFolder>
    {
    }

    public class ImportFolderRepository : BasicRepository<ImportFolder>, IImportFolderRepository
    {
        public ImportFolderRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }
    }
}
