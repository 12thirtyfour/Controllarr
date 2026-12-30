using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Controllarr.Common.Extensions;
using Controllarr.Core.Languages;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Parser.Model
{
    public class ParsedGameInfo
    {
        public string ReleaseTitle { get; set; }
        public string SeriesTitle { get; set; }
        public SeriesTitleInfo SeriesTitleInfo { get; set; }
        public QualityModel Quality { get; set; }
        public List<int> RegionNumbers { get; set; } = [];

        // TODO: Remove this once `RegionNumbers` replaces `RegionNumber`
        [JsonPropertyOrder(-1)]
        public int? RegionNumber
        {
            get => RegionNumbers.Count > 0 ? RegionNumbers[0] : null;
            set => RegionNumbers = value.HasValue ? [value.Value] : [];
        }

        public int[] GameNumbers { get; set; }
        public int[] AbsoluteEpisodeNumbers { get; set; }
        public decimal[] SpecialAbsoluteEpisodeNumbers { get; set; }
        public string ReleaseDate { get; set; }
        public List<Language> Languages { get; set; }
        public bool FullSeason { get; set; }
        public bool IsPartialSeason { get; set; }
        public bool IsMultiSeason => RegionNumbers.Count > 1;
        public bool IsSeasonExtra { get; set; }
        public bool IsSeasonTitle { get; set; }
        public bool IsSplitEpisode { get; set; }
        public bool IsMiniSeries { get; set; }
        public bool Special { get; set; }
        public string ReleaseGroup { get; set; }
        public string ReleaseHash { get; set; }
        public int SeasonPart { get; set; }
        public string ReleaseTokens { get; set; }
        public int? DailyPart { get; set; }

        public ParsedGameInfo()
        {
            GameNumbers = Array.Empty<int>();
            AbsoluteEpisodeNumbers = Array.Empty<int>();
            SpecialAbsoluteEpisodeNumbers = Array.Empty<decimal>();
            Languages = new List<Language>();
        }

        public bool IsDaily
        {
            get
            {
                return !string.IsNullOrWhiteSpace(ReleaseDate);
            }

            private set
            {
            }
        }

        public bool IsAbsoluteNumbering
        {
            get
            {
                return AbsoluteEpisodeNumbers.Any();
            }

            private set
            {
            }
        }

        public bool IsPossibleSpecialEpisode
        {
            get
            {
                return ((ReleaseDate.IsNullOrWhiteSpace() &&
                       SeriesTitle.IsNullOrWhiteSpace() &&
                       (GameNumbers.Length == 0 || RegionNumber == 0)) || (!SeriesTitle.IsNullOrWhiteSpace() && Special)) ||
                       (GameNumbers.Length == 1 && GameNumbers[0] == 0);
            }

            private set
            {
            }
        }

        public bool IsPossibleSceneSeasonSpecial
        {
            get
            {
                return RegionNumber.HasValue && RegionNumber != 0 && GameNumbers.Length == 1 && GameNumbers[0] == 0;
            }

            private set
            {
            }
        }

        public ReleaseType ReleaseType
        {
            get
            {
                if (GameNumbers.Length > 1 || AbsoluteEpisodeNumbers.Length > 1)
                {
                    return Model.ReleaseType.MultiEpisode;
                }

                if (GameNumbers.Length == 1 || AbsoluteEpisodeNumbers.Length == 1)
                {
                    return Model.ReleaseType.SingleEpisode;
                }

                if (FullSeason)
                {
                    return Model.ReleaseType.SeasonPack;
                }

                return Model.ReleaseType.Unknown;
            }
        }

        public override string ToString()
        {
            var gameString = "[Unknown Game]";

            if (IsDaily && GameNumbers.Empty())
            {
                gameString = string.Format("{0}", ReleaseDate);
            }
            else if (FullSeason)
            {
                if (IsMultiSeason)
                {
                    gameString = string.Format("Regions {0}-{1}", Controllarr.Core.Games.RegionHelper.GetRegionName(RegionNumbers.First()), Controllarr.Core.Games.RegionHelper.GetRegionName(RegionNumbers.Last()));
                }
                else
                {
                    gameString = RegionNumber.HasValue ? Controllarr.Core.Games.RegionHelper.GetRegionName(RegionNumber.Value) : "[Unknown Region]";
                }
            }
            else if (GameNumbers != null && GameNumbers.Any())
            {
                var region = RegionNumber.HasValue ? Controllarr.Core.Games.RegionHelper.GetRegionName(RegionNumber.Value) : "Game";
                gameString = string.Format("{0} #{1}", region, string.Join("-", GameNumbers));
            }
            else if (AbsoluteEpisodeNumbers != null && AbsoluteEpisodeNumbers.Any())
            {
                gameString = string.Format("Game #{0}", string.Join("-", AbsoluteEpisodeNumbers));
            }
            else if (Special)
            {
                var region = RegionNumber.HasValue ? Controllarr.Core.Games.RegionHelper.GetRegionName(RegionNumber.Value) : "Unlicensed";
                gameString = string.Format("{0} Special", region);
            }

            return string.Format("{0} - {1} {2}", SeriesTitle, gameString, Quality);
        }
    }
}
