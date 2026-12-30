using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.Indexers.Lexaloffle
{
    public class LexaloffleParser : IParseIndexerResponse
    {
        public const string DefaultBaseUrl = "https://www.lexaloffle.com";

        private static readonly Regex CartEntryRegex = new Regex(
            @"id=""pdat_(?<lid>\d+)""[\s\S]{0,600}?href=""\?tid=(?<tid>\d+)""[\s\S]{0,600}?<div[^>]*>(?<title>[^<]+)</div>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly string _baseUrl;

        public LexaloffleParser(string baseUrl = DefaultBaseUrl)
        {
            _baseUrl = string.IsNullOrWhiteSpace(baseUrl)
                ? DefaultBaseUrl
                : baseUrl.TrimEnd('/');
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            return ParseHtml(indexerResponse?.Content);
        }

        public IList<ReleaseInfo> ParseHtml(string content)
        {
            var releases = new List<ReleaseInfo>();
            if (string.IsNullOrWhiteSpace(content))
            {
                return releases;
            }

            var seenIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (Match match in CartEntryRegex.Matches(content))
            {
                var lid = match.Groups["lid"].Value.Trim();
                var tid = match.Groups["tid"].Value.Trim();
                var rawTitle = WebUtility.HtmlDecode(match.Groups["title"].Value ?? string.Empty).Trim();

                if (string.IsNullOrWhiteSpace(lid) || string.IsNullOrWhiteSpace(rawTitle) || !seenIds.Add(lid))
                {
                    continue;
                }

                releases.Add(new ReleaseInfo
                {
                    Guid = $"lexaloffle-{lid}",
                    Title = $"{rawTitle} (PICO-8).p8.png",
                    DownloadUrl = $"{_baseUrl}/bbs/get_cart.php?cat=7&lid={lid}",
                    InfoUrl = string.IsNullOrWhiteSpace(tid) ? _baseUrl : $"{_baseUrl}/bbs/?tid={tid}",
                    Indexer = "Lexaloffle BBS",
                    IndexerPriority = 50,
                    Container = "p8.png",
                    DownloadProtocol = DownloadProtocol.Http,
                    Size = 32768,
                    PublishDate = DateTime.UtcNow
                });
            }

            return releases;
        }
    }
}
