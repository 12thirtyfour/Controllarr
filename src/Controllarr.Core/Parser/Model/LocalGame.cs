using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Parser.Model
{
    public class LocalGame
    {
        public string Path { get; set; }
        public long Size { get; set; }
        public ParsedGameInfo FileEpisodeInfo { get; set; }
        public ParsedGameInfo DownloadClientEpisodeInfo { get; set; }
        public DownloadClientItem DownloadItem { get; set; }
        public ParsedGameInfo FolderEpisodeInfo { get; set; }
        public Platform Series { get; set; }
        public List<Game> Episodes { get; set; } = [];
        public List<DeletedRomFile> OldFiles { get; set; }
        public QualityModel Quality { get; set; }
        public List<Language> Languages { get; set; } = [];
        public IndexerFlags IndexerFlags { get; set; }
        public ReleaseType ReleaseType { get; set; }
        public bool ExistingFile { get; set; }
        public bool SceneSource { get; set; }
        public string ReleaseGroup { get; set; }
        public string ReleaseHash { get; set; }
        public string ChdHash { get; set; }
        public string SceneName { get; set; }
        public bool OtherVideoFiles { get; set; }
        public GrabbedReleaseInfo Release { get; set; }
        internal bool ReleaseInfoLoaded { get; set; }
        public bool ScriptImported { get; set; }
        public string FileNameBeforeRename { get; set; }
        public bool ShouldImportExtras { get; set; }
        public List<string> PossibleExtraFiles { get; set; }
        public bool RomHashVerified { get; set; }
        public bool IsCorruptArchive { get; set; }
        public Dictionary<string, string> RomHashes { get; set; } = new Dictionary<string, string>();

        public int SeasonNumber
        {
            get
            {
                var seasons = Episodes.Select(c => c.RegionNumber).Distinct().ToList();

                if (seasons.Empty())
                {
                    throw new InvalidRegionException("Expected one region, but found none");
                }

                if (seasons.Count > 1)
                {
                    throw new InvalidRegionException("Expected one region, but found {0} ({1})", seasons.Count, string.Join(", ", seasons));
                }

                return seasons.Single();
            }
        }

        public bool IsSpecial => SeasonNumber == 0;

        public override string ToString()
        {
            return Path;
        }

        public string GetSceneOrFileName()
        {
            if (SceneName.IsNotNullOrWhiteSpace())
            {
                return SceneName;
            }

            if (Path.IsNotNullOrWhiteSpace())
            {
                return System.IO.Path.GetFileNameWithoutExtension(Path);
            }

            return string.Empty;
        }

        public RomFile ToEpisodeFile()
        {
            var episodeFile = new RomFile
            {
                DateAdded = DateTime.UtcNow,
                PlatformId = Series.Id,
                Path = Path.CleanFilePath(),
                Quality = Quality ?? new QualityModel(RomHashVerified ? Qualities.Quality.VerifiedGoodDump : Qualities.Quality.Unknown),
                Platform = Series,
                RegionNumber = SeasonNumber,
                Games = Episodes,
                ReleaseGroup = ReleaseGroup,
                ReleaseHash = ReleaseHash,
                ChdHash = ChdHash,
                Languages = Languages,
                IndexerFlags = IndexerFlags,
                ReleaseType = ReleaseType,
                SceneName = SceneName,
                OriginalFilePath = GetOriginalFilePath()
            };

            if (Series.Path.IsParentPath(episodeFile.Path))
            {
                episodeFile.RelativePath = Series.Path.GetRelativePath(Path.CleanFilePath());
            }

            if (episodeFile.ReleaseType == ReleaseType.Unknown)
            {
                episodeFile.ReleaseType = DownloadClientEpisodeInfo?.ReleaseType ??
                                          FolderEpisodeInfo?.ReleaseType ??
                                          FileEpisodeInfo?.ReleaseType ??
                                          ReleaseType.Unknown;
            }

            return episodeFile;
        }

        private string GetOriginalFilePath()
        {
            if (FolderEpisodeInfo != null)
            {
                var folderPath = Path.GetAncestorPath(FolderEpisodeInfo.ReleaseTitle);

                if (folderPath != null)
                {
                    return folderPath.GetParentPath().GetRelativePath(Path);
                }
            }

            var parentPath = Path.GetParentPath();
            var grandparentPath = parentPath.GetParentPath();

            if (grandparentPath != null)
            {
                return grandparentPath.GetRelativePath(Path);
            }

            return System.IO.Path.GetFileName(Path);
        }
    }
}
