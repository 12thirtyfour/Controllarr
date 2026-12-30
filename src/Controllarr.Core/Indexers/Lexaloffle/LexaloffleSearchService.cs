using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Controllarr.Common.Extensions;
using Controllarr.Common.Http;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.Indexers.Lexaloffle
{
    public interface ILexaloffleSearchService
    {
        Task<IList<ReleaseInfo>> SearchAsync(SearchCriteriaBase searchCriteria);
    }

    public class LexaloffleSearchService : ILexaloffleSearchService
    {
        private readonly IHttpClient _httpClient;
        private readonly Logger _logger;
        private readonly LexaloffleParser _parser;

        public LexaloffleSearchService(IHttpClient httpClient, Logger logger)
        {
            _httpClient = httpClient;
            _logger = logger;
            _parser = new LexaloffleParser();
        }

        public async Task<IList<ReleaseInfo>> SearchAsync(SearchCriteriaBase searchCriteria)
        {
            if (searchCriteria?.Series == null || _httpClient == null)
            {
                return Array.Empty<ReleaseInfo>();
            }

            var targetSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(
                searchCriteria.Series.TitleSlug,
                searchCriteria.Series.Title);

            if (!string.Equals(targetSlug, "pico8", StringComparison.OrdinalIgnoreCase))
            {
                return Array.Empty<ReleaseInfo>();
            }

            var urls = BuildQueryUrls(searchCriteria);
            if (urls.Count == 0)
            {
                return Array.Empty<ReleaseInfo>();
            }

            var results = new List<ReleaseInfo>();
            var seenGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var url in urls)
            {
                try
                {
                    var request = new HttpRequest(url)
                    {
                        SuppressHttpError = true,
                        RequestTimeout = TimeSpan.FromSeconds(15)
                    };

                    var response = await _httpClient.ExecuteAsync(request);
                    if (response == null || response.HasHttpError || string.IsNullOrWhiteSpace(response.Content))
                    {
                        continue;
                    }

                    foreach (var release in _parser.ParseHtml(response.Content))
                    {
                        if (seenGuids.Add(release.Guid))
                        {
                            results.Add(release);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Lexaloffle BBS search failed for {0}", url);
                }
            }

            return results;
        }

        private static List<string> BuildQueryUrls(SearchCriteriaBase searchCriteria)
        {
            var urls = new List<string>();
            var isPlatformCollection = searchCriteria is SeasonSearchCriteria { IsPlatformCollectionSearch: true };

            if (isPlatformCollection || searchCriteria.Episodes == null || !searchCriteria.Episodes.Any())
            {
                urls.Add($"{LexaloffleParser.DefaultBaseUrl}/bbs/lister.php?use_hxc=1&cat=7&sub=2&mode=carts&page=1");
                return urls;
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

                urls.Add($"{LexaloffleParser.DefaultBaseUrl}/bbs/lister.php?use_hxc=1&cat=7&sub=2&mode=carts&search={Uri.EscapeDataString(cleanTitle)}");
            }

            return urls;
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
