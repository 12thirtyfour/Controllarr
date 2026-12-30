using System;
using System.Collections.Generic;
using System.IO;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;
using Controllarr.Http.REST;

namespace Controllarr.Api.V3.RomFiles
{
    public class RomFileResource : RestResource
    {
        public int PlatformId { get; set; }
        public int RegionNumber { get; set; }
        public string RelativePath { get; set; }
        public string Path { get; set; }
        public long Size { get; set; }
        public DateTime DateAdded { get; set; }
        public string SceneName { get; set; }
        public string ReleaseGroup { get; set; }
        public List<Language> Languages { get; set; }
        public QualityModel Quality { get; set; }
        public int? IndexerFlags { get; set; }
        public ReleaseType? ReleaseType { get; set; }

        public bool QualityCutoffNotMet { get; set; }
    }

    public static class RomFileResourceMapper
    {
        public static RomFileResource ToResource(this RomFile model, Controllarr.Core.Platforms.Platform series, IUpgradableSpecification upgradableSpecification)
        {
            if (model == null)
            {
                return null;
            }

            model.Platform = series;

            return new RomFileResource
            {
                Id = model.Id,

                PlatformId = model.PlatformId,
                RegionNumber = model.RegionNumber,
                RelativePath = model.RelativePath,
                Path = Path.Combine(series.Path, model.RelativePath),
                Size = model.Size,
                DateAdded = model.DateAdded,
                SceneName = model.SceneName,
                ReleaseGroup = model.ReleaseGroup,
                Languages = model.Languages,
                Quality = model.Quality,
                QualityCutoffNotMet = upgradableSpecification.QualityCutoffNotMet(series.QualityProfile.Value, model.Quality),
                IndexerFlags = (int)model.IndexerFlags,
                ReleaseType = model.ReleaseType,
            };
        }
    }
}
