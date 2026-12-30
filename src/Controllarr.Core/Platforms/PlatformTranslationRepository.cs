using System.Collections.Generic;
using Controllarr.Core.Datastore;
using Controllarr.Core.Messaging.Events;

namespace Controllarr.Core.Platforms
{
    public interface IPlatformTranslationRepository : IBasicRepository<PlatformTranslation>
    {
        List<PlatformTranslation> GetTranslations(int seriesId);
        void DeleteTranslations(List<int> seriesIds);
    }

    public class PlatformTranslationRepository : BasicRepository<PlatformTranslation>, IPlatformTranslationRepository
    {
        public PlatformTranslationRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<PlatformTranslation> GetTranslations(int seriesId)
        {
            return Query(c => c.PlatformId == seriesId);
        }

        public void DeleteTranslations(List<int> seriesIds)
        {
            Delete(t => seriesIds.Contains(t.PlatformId));
        }
    }
}
