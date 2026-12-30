using System.Text.RegularExpressions;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace Controllarr.Api.V5.MediaCovers;

[V5ApiController]
public class MediaCoverController : Controller
{
    private static readonly Regex RegexResizedImage = new(@"-\d+\.jpg$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly IAppFolderInfo _appFolderInfo;
    private readonly IDiskProvider _diskProvider;
    private readonly IContentTypeProvider _mimeTypeProvider;

    public MediaCoverController(IAppFolderInfo appFolderInfo, IDiskProvider diskProvider)
    {
        _appFolderInfo = appFolderInfo;
        _diskProvider = diskProvider;
        _mimeTypeProvider = new FileExtensionContentTypeProvider();
    }

    [HttpGet(@"{platformId:int}/{filename:regex((.+)\.(jpg|png|gif))}")]
    [Produces("image/jpeg", "image/png", "image/gif")]
    public Results<PhysicalFileHttpResult, NotFound> GetMediaCover(int platformId, string filename)
    {
        if (string.IsNullOrWhiteSpace(filename) ||
            filename.Contains("..") ||
            filename.Contains('/') ||
            filename.Contains('\\') ||
            Path.GetFileName(filename) != filename)
        {
            return TypedResults.NotFound();
        }

        var mediaCoverDir = Path.GetFullPath(Path.Combine(_appFolderInfo.GetAppDataPath(), "MediaCover", platformId.ToString()));
        var filePath = Path.GetFullPath(Path.Combine(mediaCoverDir, filename));
        var expectedPrefix = Path.TrimEndingDirectorySeparator(mediaCoverDir) + Path.DirectorySeparatorChar;
        if (!filePath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return TypedResults.NotFound();
        }

        if (!_diskProvider.FileExists(filePath) || _diskProvider.GetFileSize(filePath) == 0)
        {
            var baseFilePath = RegexResizedImage.Replace(filePath, ".jpg");

            if (baseFilePath == filePath || !_diskProvider.FileExists(baseFilePath))
            {
                return TypedResults.NotFound();
            }

            filePath = baseFilePath;
        }

        return TypedResults.PhysicalFile(filePath, GetContentType(filePath));
    }

    private string GetContentType(string filePath)
    {
        if (!_mimeTypeProvider.TryGetContentType(filePath, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        return contentType;
    }
}
