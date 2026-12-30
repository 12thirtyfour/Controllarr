using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Controllarr.Common.Disk;
using Controllarr.Core.Configuration;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.MetadataSource.Game
{
    internal static class GamelistXmlGenerator
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private static readonly ConcurrentDictionary<string, object> GamelistWriteLocks =
            new(StringComparer.OrdinalIgnoreCase);

        internal static string GeneratePlatformGamelistXml(
            Platform platform,
            IConfigService configService,
            IDiskProvider diskProvider,
            IMediaFileService mediaFileService,
            IGameService episodeService)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || !configService.MetadataGenerateGamelistXml)
            {
                return null;
            }

            if (diskProvider != null && !diskProvider.FolderExists(platform.Path))
            {
                return null;
            }

            var romFiles = mediaFileService?.GetFilesBySeries(platform.Id) ?? new List<RomFile>();
            var games = episodeService?.GetEpisodeBySeries(platform.Id) ?? new List<Platforms.Game>();
            var gamesByFileId = games
                .Where(g => g.RomFileId > 0)
                .GroupBy(g => g.RomFileId)
                .ToDictionary(grp => grp.Key, grp => grp.First());

            var gameListEl = new XElement("gameList");

            foreach (var romFile in romFiles.OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(romFile.RelativePath))
                {
                    continue;
                }

                gamesByFileId.TryGetValue(romFile.Id, out var matchedGame);
                var displayName = matchedGame?.Title ?? Path.GetFileNameWithoutExtension(romFile.RelativePath);
                var relativeUnixPath = "./" + romFile.RelativePath.Replace('\\', '/').TrimStart('/');
                var cleanFileStem = Path.GetFileNameWithoutExtension(romFile.RelativePath);

                var gameEl = new XElement(
                    "game",
                    new XElement("path", relativeUnixPath),
                    new XElement("name", displayName));

                if (configService.MetadataPublishingMetadata)
                {
                    if (!string.IsNullOrWhiteSpace(matchedGame?.Overview))
                    {
                        gameEl.Add(new XElement("desc", matchedGame.Overview));
                    }

                    if (matchedGame?.ReleaseDateUtc.HasValue == true)
                    {
                        gameEl.Add(new XElement("releasedate", matchedGame.ReleaseDateUtc.Value.ToString("yyyyMMddT000000")));
                    }

                    var manufacturer = platform.Title;
                    if (!string.IsNullOrWhiteSpace(manufacturer))
                    {
                        gameEl.Add(new XElement("developer", manufacturer));
                        gameEl.Add(new XElement("publisher", manufacturer));
                    }
                }

                if (configService.MetadataBoxArt2d || configService.MetadataBoxArt3d)
                {
                    gameEl.Add(new XElement("image", $"./media/box2d/{cleanFileStem}.png"));
                }

                if (configService.MetadataClearLogos)
                {
                    gameEl.Add(new XElement("marquee", $"./media/marquee/{cleanFileStem}.png"));
                }

                if (configService.MetadataVideoPreviews)
                {
                    gameEl.Add(new XElement("video", $"./media/videos/{cleanFileStem}.mp4"));
                }

                if (configService.MetadataManualsPdf)
                {
                    gameEl.Add(new XElement("manual", $"./media/manuals/{cleanFileStem}.pdf"));
                }

                gameListEl.Add(gameEl);
            }

            var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), gameListEl);
            var xmlContent = doc.Declaration + Environment.NewLine + doc.ToString();

            var gamelistPath = Path.Combine(platform.Path, "gamelist.xml");
            if (diskProvider != null)
            {
                var lockKey = gamelistPath;
                try
                {
                    lockKey = Path.GetFullPath(gamelistPath);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException || ex is System.Security.SecurityException)
                {
                    Logger.Trace(ex, "Invalid gamelist path {0}; using raw lock key", gamelistPath);

                    // Fall back to raw path if platform.Path is non-standard in tests
                }

                var writeLock = GamelistWriteLocks.GetOrAdd(lockKey, _ => new object());
                lock (writeLock)
                {
                    var tempPath = gamelistPath + ".tmp";
                    diskProvider.WriteAllText(tempPath, xmlContent);
                    if (diskProvider.FileExists(tempPath))
                    {
                        diskProvider.MoveFile(tempPath, gamelistPath, true);
                    }
                    else
                    {
                        diskProvider.WriteAllText(gamelistPath, xmlContent);
                    }
                }
            }

            return xmlContent;
        }
    }
}
