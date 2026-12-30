using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IPlatformTranslationService
    {
        List<PlatformTranslation> GetTranslations();
        List<PlatformTranslation> GetTranslations(int platformId);
        List<PlatformTranslation> UpdateTranslations(int platformId, List<PlatformTranslation> translations);
    }

    public class PlatformTranslationService : IPlatformTranslationService, IHandleAsync<PlatformDeletedEvent>
    {
        private readonly IPlatformTranslationRepository _seriesTranslationRepository;
        private readonly Logger _logger;

        public PlatformTranslationService(IPlatformTranslationRepository seriesTranslationRepository, Logger logger)
        {
            _seriesTranslationRepository = seriesTranslationRepository;
            _logger = logger;
        }

        public List<PlatformTranslation> GetTranslations()
        {
            return _seriesTranslationRepository.All().ToList();
        }

        public List<PlatformTranslation> GetTranslations(int platformId)
        {
            return _seriesTranslationRepository.GetTranslations(platformId);
        }

        public List<PlatformTranslation> UpdateTranslations(int platformId, List<PlatformTranslation> translations)
        {
            var toAdd = new List<PlatformTranslation>();
            var toUpdate = new List<PlatformTranslation>();
            var existing = GetTranslations(platformId);

            translations.ForEach(translation =>
            {
                var existingTranslation = existing.FirstOrDefault(e => e.Language == translation.Language);

                translation.PlatformId = platformId;

                if (existingTranslation == null)
                {
                    toAdd.Add(translation);
                }
                else
                {
                    translation.Id = existingTranslation.Id;

                    toUpdate.Add(translation);
                    existing.Remove(existingTranslation);
                }
            });

            _seriesTranslationRepository.InsertMany(toAdd);
            _seriesTranslationRepository.UpdateMany(toUpdate);
            _seriesTranslationRepository.DeleteMany(existing);

            return translations;
        }

        public void HandleAsync(PlatformDeletedEvent message)
        {
            _seriesTranslationRepository.DeleteTranslations(message.Series.Select(s => s.Id).ToList());
        }
    }
}
