using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.Indexers.Lexaloffle
{
    public class LexaloffleRequestGenerator : IIndexerRequestGenerator
    {
        public LexaloffleIndexerSettings Settings { get; set; }

        public virtual IndexerPageableRequestChain GetRecentRequests()
        {
            return new IndexerPageableRequestChain();
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(SingleEpisodeSearchCriteria searchCriteria)
        {
            return GetSearchRequestsForTitles(searchCriteria);
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(SeasonSearchCriteria searchCriteria)
        {
            return GetSearchRequestsForTitles(searchCriteria);
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(DailyEpisodeSearchCriteria searchCriteria)
        {
            return GetSearchRequestsForTitles(searchCriteria);
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(DailySeasonSearchCriteria searchCriteria)
        {
            return GetSearchRequestsForTitles(searchCriteria);
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(AnimeEpisodeSearchCriteria searchCriteria)
        {
            return GetSearchRequestsForTitles(searchCriteria);
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(AnimeSeasonSearchCriteria searchCriteria)
        {
            return GetSearchRequestsForTitles(searchCriteria);
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(SpecialEpisodeSearchCriteria searchCriteria)
        {
            return GetSearchRequestsForTitles(searchCriteria);
        }

        private IndexerPageableRequestChain GetSearchRequestsForTitles(SearchCriteriaBase searchCriteria)
        {
            var chain = new IndexerPageableRequestChain();
            if (searchCriteria?.Series == null)
            {
                return chain;
            }

            var targetSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(
                searchCriteria.Series.TitleSlug,
                searchCriteria.Series.Title);

            if (!string.Equals(targetSlug, "pico8", StringComparison.OrdinalIgnoreCase))
            {
                return chain;
            }

            var baseUrl = Settings?.BaseUrl?.TrimEnd('/') ?? "https://www.lexaloffle.com";
            var isPlatformCollection = searchCriteria is SeasonSearchCriteria { IsPlatformCollectionSearch: true };

            if (isPlatformCollection || searchCriteria.Episodes == null || !searchCriteria.Episodes.Any())
            {
                var browseUrl = $"{baseUrl}/bbs/lister.php?use_hxc=1&cat=7&sub=2&mode=carts&page=1";
                chain.Add(new[] { new IndexerRequest(new HttpRequest(browseUrl)) });
                return chain;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var episode in searchCriteria.Episodes)
            {
                if (episode == null || episode.Title.IsNullOrWhiteSpace())
                {
                    continue;
                }

                var cleanTitle = CleanTitleForQuery(episode.Title);
                if (string.IsNullOrWhiteSpace(cleanTitle) || !seen.Add(cleanTitle))
                {
                    continue;
                }

                var searchUrl = $"{baseUrl}/bbs/lister.php?use_hxc=1&cat=7&sub=2&mode=carts&search={Uri.EscapeDataString(cleanTitle)}";
                chain.Add(new[] { new IndexerRequest(new HttpRequest(searchUrl)) });
            }

            return chain;
        }

        private static string CleanTitleForQuery(string rawTitle)
        {
            var clean = rawTitle;
            var parenIdx = clean.IndexOf('(');
            if (parenIdx > 0)
            {
                clean = clean.Substring(0, parenIdx);
            }

            var bracketIdx = clean.IndexOf('[');
            if (bracketIdx > 0)
            {
                clean = clean.Substring(0, bracketIdx);
            }

            clean = Regex.Replace(clean, @"[:;!?,]+", " ");
            clean = Regex.Replace(clean, @"\s{2,}", " ");
            return clean.Trim();
        }
    }
}
