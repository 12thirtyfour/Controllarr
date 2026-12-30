using System.IO;
using System.Linq;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class PlatformFormatSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        // In a real implementation this would be injected
        private readonly PlatformFormatSettings _platformFormatSettings;

        public PlatformFormatSpecification(Logger logger)
        {
            _logger = logger;
            _platformFormatSettings = new PlatformFormatSettings(); // Mock for now
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            var fileInfo = new FileInfo(localEpisode.Path);
            var extension = Path.GetExtension(localEpisode.Path)?.ToLowerInvariant() ?? string.Empty;
            var effectiveLength = fileInfo.Exists ? DiscSheetHelper.GetEffectiveFileSize(localEpisode.Path) : fileInfo.Length;

            // Zero-byte/corrupt stub rejection (allow verified small retro ROMs < 1KB such as VC 4000 titles)
            if (effectiveLength <= 0 || (!localEpisode.RomHashVerified && effectiveLength < 1024))
            {
                _logger.Debug("Rejecting file {0}: Size is less than 1KB ({1} bytes)", localEpisode.Path, effectiveLength);
                return ImportSpecDecision.Reject(ImportRejectionReason.PlatformFormatRejected, "File is less than 1KB (corrupt/stub)");
            }

            if (ArchiveRepackService.IsArchiveExtension(extension) &&
                fileInfo.Exists &&
                !ArchiveRepackService.HasValidRomEntries(localEpisode.Path))
            {
                _logger.Debug("Rejecting archive {0}: No valid ROM files found inside archive", localEpisode.Path);
                return ImportSpecDecision.Reject(ImportRejectionReason.PlatformFormatRejected, "Archive contains no valid ROM files");
            }

            if (localEpisode.Series != null &&
                !PlatformCompatibilityValidator.IsLocalFileCompatible(localEpisode.Path, localEpisode.Series.TitleSlug, localEpisode.Series.Title))
            {
                _logger.Debug("Rejecting file {0}: Extension/format is not compatible with platform {1}", localEpisode.Path, localEpisode.Series.Title);
                return ImportSpecDecision.Reject(ImportRejectionReason.PlatformFormatRejected, $"File format '{extension}' is not compatible with platform '{localEpisode.Series.Title}'");
            }

            // Check profiles if available (mocked logic)
            var profile = _platformFormatSettings.Profiles.FirstOrDefault();
            if (profile != null)
            {
                if (!profile.AllowedExtensions.Contains(extension) && !profile.AllowedCustomExtensions.Contains(extension))
                {
                    return ImportSpecDecision.Reject(ImportRejectionReason.PlatformFormatRejected, $"Extension {extension} not allowed for platform");
                }

                if (effectiveLength < profile.MinimumSizeBytes)
                {
                    return ImportSpecDecision.Reject(ImportRejectionReason.PlatformFormatRejected, $"File smaller than allowed minimum: {effectiveLength} < {profile.MinimumSizeBytes}");
                }

                if (effectiveLength > profile.MaximumSizeBytes)
                {
                    return ImportSpecDecision.Reject(ImportRejectionReason.PlatformFormatRejected, $"File larger than allowed maximum: {effectiveLength} > {profile.MaximumSizeBytes}");
                }
            }

            return ImportSpecDecision.Accept();
        }
    }
}
