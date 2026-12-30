using System.Collections.Generic;
using System.Net;
using Controllarr.Api.V3.Platforms;
using RestSharp;

namespace Controllarr.Integration.Test.Client
{
    public class PlatformClient : ClientBase<PlatformResource>
    {
        public PlatformClient(IRestClient restClient, string apiKey)
            : base(restClient, apiKey)
        {
        }

        public List<PlatformResource> Lookup(string term)
        {
            var request = BuildRequest("lookup");
            request.AddQueryParameter("term", term);
            return Get<List<PlatformResource>>(request);
        }

        public List<PlatformResource> Editor(SeriesEditorResource series)
        {
            var request = BuildRequest("editor");
            request.AddJsonBody(series);
            return Put<List<PlatformResource>>(request);
        }

        public PlatformResource Put(PlatformResource series, bool moveFiles)
        {
            var request = BuildRequest();
            request.AddQueryParameter("moveFiles", moveFiles.ToString());
            request.AddJsonBody(series);
            return Put<PlatformResource>(request);
        }

        public PlatformResource Get(string slug, HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            var request = BuildRequest(slug);
            return Get<PlatformResource>(request, statusCode);
        }
    }

    public class SystemInfoClient : ClientBase<PlatformResource>
    {
        public SystemInfoClient(IRestClient restClient, string apiKey)
            : base(restClient, apiKey)
        {
        }
    }
}
