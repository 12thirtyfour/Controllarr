using System.IO;
using System.Linq;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class HiddenRegionSpecification : IImportDecisionEngineSpecification
    {
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public HiddenRegionSpecification(IConfigService configService, Logger logger)
        {
            _configService = configService;
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (localEpisode == null || _configService == null)
            {
                return ImportSpecDecision.Accept();
            }

            var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService.HiddenRegions);
            if (hiddenRegions.Count == 0)
            {
                return ImportSpecDecision.Accept();
            }

            if (localEpisode.Episodes != null && localEpisode.Episodes.Count > 0)
            {
                var hiddenGame = localEpisode.Episodes.FirstOrDefault(ep => ep != null && hiddenRegions.Contains(ep.RegionNumber));
                if (hiddenGame != null)
                {
                    var regionName = GameCatalogProxy.GetRegionDisplayName(hiddenGame.RegionNumber);
                    _logger.Debug("Rejecting '{0}' because region '{1}' is hidden in Collection Settings.", localEpisode.Path, regionName);
                    return ImportSpecDecision.Reject(
                        ImportRejectionReason.HiddenRegion,
                        $"Region '{regionName}' is hidden in Collection Settings and will not be imported.");
                }
            }
            else if (localEpisode.FileEpisodeInfo?.RegionNumber.HasValue == true && hiddenRegions.Contains(localEpisode.FileEpisodeInfo.RegionNumber.Value))
            {
                var regionName = GameCatalogProxy.GetRegionDisplayName(localEpisode.FileEpisodeInfo.RegionNumber.Value);
                _logger.Debug("Rejecting '{0}' because region '{1}' is hidden in Collection Settings.", localEpisode.Path, regionName);
                return ImportSpecDecision.Reject(
                    ImportRejectionReason.HiddenRegion,
                    $"Region '{regionName}' is hidden in Collection Settings and will not be imported.");
            }

            if (hiddenRegions.Contains(GameCatalogProxy.RegionBios) &&
                !string.IsNullOrWhiteSpace(localEpisode.Path) &&
                RegionHelper.IsBios(Path.GetFileName(localEpisode.Path), localEpisode.FileEpisodeInfo?.ReleaseTitle, null, localEpisode.Path))
            {
                _logger.Debug("Rejecting BIOS file '{0}' because BIOS region is hidden in Collection Settings.", localEpisode.Path);
                return ImportSpecDecision.Reject(
                    ImportRejectionReason.HiddenRegion,
                    "Region 'BIOS' is hidden in Collection Settings and will not be imported.");
            }

            return ImportSpecDecision.Accept();
        }
    }
}
