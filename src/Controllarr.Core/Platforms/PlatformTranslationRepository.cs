using System.Collections.Generic;
using Controllarr.Core.Datastore;
using Controllarr.Core.Messaging.Events;

namespace Controllarr.Core.Platforms
{
    public interface IPlatformTranslationRepository : IBasicRepository<PlatformTranslation>
    {
        List<PlatformTranslation> GetTranslations(int platformId);
        void DeleteTranslations(List<int> platformIds);
    }

    public class PlatformTranslationRepository : BasicRepository<PlatformTranslation>, IPlatformTranslationRepository
    {
        public PlatformTranslationRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<PlatformTranslation> GetTranslations(int platformId)
        {
            return Query(c => c.PlatformId == platformId);
        }

        public void DeleteTranslations(List<int> platformIds)
        {
            Delete(t => platformIds.Contains(t.PlatformId));
        }
    }
}
