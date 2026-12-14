using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Lexaloffle
{
    public class LexaloffleParser : IParseIndexerResponse
    {
        private static readonly Regex CartEntryRegex = new Regex(
            @"id=""pdat_(?<lid>\d+)""[\s\S]{0,600}?href=""\?tid=(?<tid>\d+)""[\s\S]{0,600}?<div[^>]*>(?<title>[^<]+)</div>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly LexaloffleIndexerSettings _settings;

        public LexaloffleParser(LexaloffleIndexerSettings settings)
        {
            _settings = settings;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            var releases = new List<ReleaseInfo>();
            var content = indexerResponse?.Content;
            if (string.IsNullOrWhiteSpace(content))
            {
                return releases;
            }

            var baseUrl = _settings?.BaseUrl?.TrimEnd('/') ?? "https://www.lexaloffle.com";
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
                    DownloadUrl = $"{baseUrl}/bbs/get_cart.php?cat=7&lid={lid}",
                    InfoUrl = string.IsNullOrWhiteSpace(tid) ? baseUrl : $"{baseUrl}/bbs/?tid={tid}",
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
