using System.Linq;
using Controllarr.Core.Download;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators.Augmenters.Language
{
    public class AugmentLanguageFromFolder : IAugmentLanguage
    {
        public int Order => 2;
        public string Name => "FolderName";

        public AugmentLanguageResult AugmentLanguage(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            var languages = localEpisode.FolderEpisodeInfo?.Languages;

            if (languages == null)
            {
                return null;
            }

            foreach (var episode in localEpisode.Episodes)
            {
                var episodeTitleLanguage = LanguageParser.ParseLanguages(episode.Title);

                languages = languages.Except(episodeTitleLanguage).ToList();
            }

            return new AugmentLanguageResult(languages, Confidence.Foldername);
        }
    }
}
