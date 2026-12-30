using System;
using System.Collections.Generic;
using Controllarr.Api.V3.Games;
using Controllarr.Api.V3.Platforms;
using Controllarr.Core.History;
using Controllarr.Core.Languages;
using Controllarr.Core.Qualities;
using Controllarr.Http.REST;

namespace Controllarr.Api.V3.History
{
    public class HistoryResource : RestResource
    {
        public int EpisodeId { get; set; }
        public int SeriesId { get; set; }
        public string SourceTitle { get; set; }
        public List<Language> Languages { get; set; }
        public QualityModel Quality { get; set; }
        public bool QualityCutoffNotMet { get; set; }
        public DateTime Date { get; set; }
        public string DownloadId { get; set; }

        public GameHistoryEventType EventType { get; set; }

        public Dictionary<string, string> Data { get; set; }

        public EpisodeResource Episode { get; set; }
        public SeriesResource Series { get; set; }
    }

    public static class HistoryResourceMapper
    {
        public static HistoryResource ToResource(this GameHistory model)
        {
            if (model == null)
            {
                return null;
            }

            return new HistoryResource
            {
                Id = model.Id,

                EpisodeId = model.GameId,
                SeriesId = model.PlatformId,
                SourceTitle = model.SourceTitle,
                Languages = model.Languages,
                Quality = model.Quality,

                // QualityCutoffNotMet
                Date = model.Date,
                DownloadId = model.DownloadId,

                EventType = model.EventType,

                Data = model.Data

                // Episode
                // Series
            };
        }
    }
}
