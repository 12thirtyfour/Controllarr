using System.Diagnostics;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NLog;

namespace Controllarr.Api.V5.System;

[V5ApiController("system/toolchain")]
public class ToolchainStatusController : Controller
{
    private const int ToolProbeTimeoutMs = 2000;

    private readonly IConfigService _configService;
    private readonly IDatCacheService _datCacheService;
    private readonly IAppFolderInfo _appFolderInfo;
    private readonly IDiskProvider _diskProvider;
    private readonly Logger _logger;

    public ToolchainStatusController(IConfigService configService,
                                     IDatCacheService datCacheService,
                                     IAppFolderInfo appFolderInfo,
                                     IDiskProvider diskProvider,
                                     Logger logger)
    {
        _configService = configService;
        _datCacheService = datCacheService;
        _appFolderInfo = appFolderInfo;
        _diskProvider = diskProvider;
        _logger = logger;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<ToolchainStatusResource> GetToolchainStatus()
    {
        var chdmanExecutable = string.IsNullOrWhiteSpace(_configService.ChdmanPath)
            ? "chdman"
            : _configService.ChdmanPath.Trim();

        var dolphinToolExecutable = string.IsNullOrWhiteSpace(_configService.DolphinToolPath)
            ? "dolphin-tool"
            : _configService.DolphinToolPath.Trim();

        var tools = new List<ToolchainToolResource>
        {
            ProbeTool("chdman", chdmanExecutable, "help"),
            ProbeTool("dolphin-tool", dolphinToolExecutable, "--version"),
            ProbeTool("7z", "7z", "i"),
            ProbeTool("unrar", "unrar", string.Empty)
        };

        var resource = new ToolchainStatusResource
        {
            Tools = tools,
            DatCatalog = GetDatCatalogSummary(),
            AppDataSpace = GetPathSpace(_appFolderInfo.GetAppDataPath()),
            TempSpace = GetPathSpace(Path.GetTempPath())
        };

        return TypedResults.Ok(resource);
    }

    private ToolchainToolResource ProbeTool(string name, string executable, string arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            if (process == null)
            {
                return new ToolchainToolResource
                {
                    Name = name,
                    Executable = executable,
                    Available = false
                };
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            var exited = process.WaitForExit(ToolProbeTimeoutMs);
            if (!exited)
            {
                try
                {
                    process.Kill(true);
                }
                catch
                {
                }

                return new ToolchainToolResource
                {
                    Name = name,
                    Executable = executable,
                    Available = true,
                    Version = "Timed out probing version"
                };
            }

            var stdout = stdoutTask.Wait(500) ? stdoutTask.Result : string.Empty;
            var stderr = stderrTask.Wait(500) ? stderrTask.Result : string.Empty;
            var firstLine = ExtractFirstNonEmptyLine(stdout) ?? ExtractFirstNonEmptyLine(stderr);

            return new ToolchainToolResource
            {
                Name = name,
                Executable = executable,
                Available = true,
                Version = firstLine
            };
        }
        catch (Exception ex)
        {
            _logger.Trace(ex, "CLI tool '{0}' ({1}) is not available", name, executable);

            return new ToolchainToolResource
            {
                Name = name,
                Executable = executable,
                Available = false
            };
        }
    }

    private static string? ExtractFirstNonEmptyLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        foreach (var rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = rawLine.Trim();
            if (trimmed.Length > 0)
            {
                return trimmed.Length > 120 ? trimmed[..120] : trimmed;
            }
        }

        return null;
    }

    private DatCatalogSummaryResource GetDatCatalogSummary()
    {
        try
        {
            var datFiles = _datCacheService.GetAllDatFiles() ?? new List<DatFile>();
            var stats = _datCacheService.GetDatFileEntryStats() ?? new List<DatFileEntryStats>();

            DateTime? lastUpdatedUtc = datFiles.Count > 0
                ? datFiles.Max(d => d.CreatedAt)
                : null;

            return new DatCatalogSummaryResource
            {
                DatFileCount = datFiles.Count,
                TotalEntryCount = stats.Sum(s => s.TotalEntries),
                Crc32Count = stats.Sum(s => s.Crc32Count),
                Md5Count = stats.Sum(s => s.Md5Count),
                Sha1Count = stats.Sum(s => s.Sha1Count),
                ChdSha1Count = stats.Sum(s => s.ChdSha1Count),
                LastUpdatedUtc = lastUpdatedUtc
            };
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Unable to read DAT catalog summary for toolchain status");
            return new DatCatalogSummaryResource();
        }
    }

    private StoragePathSpaceResource GetPathSpace(string path)
    {
        var result = new StoragePathSpaceResource
        {
            Path = path ?? string.Empty
        };

        if (string.IsNullOrWhiteSpace(path))
        {
            return result;
        }

        try
        {
            result.FreeSpace = _diskProvider.GetAvailableSpace(path);
            result.TotalSpace = _diskProvider.GetTotalSize(path);
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "Unable to inspect disk space for '{0}'", path);
        }

        return result;
    }
}
