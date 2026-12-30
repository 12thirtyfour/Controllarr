using Controllarr.Core.Languages;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;

namespace Controllarr.Api.V5.Release;

public class ParsedGameInfoResource
{
    public string? ReleaseTitle { get; set; }
    public string? PlatformTitle { get; set; }
    public SeriesTitleInfo? PlatformTitleInfo { get; set; }
    public QualityModel? Quality { get; set; }
    public string? ReleaseGroup { get; set; }
    public string? ReleaseHash { get; set; }
    public bool FullSeason { get; set; }
    public bool IsPartialSeason { get; set; }
    public bool IsMultiSeason { get; set; }
    public bool IsSeasonExtra { get; set; }
    public int? SeasonNumber { get; set; }
    public List<int> SeasonNumbers { get; set; } = [];
    public int SeasonPart { get; set; }
    public string? ReleaseDate { get; set; }
    public int[] GameNumbers { get; set; } = [];
    public int[] AbsoluteGameNumbers { get; set; } = [];
    public decimal[] SpecialAbsoluteGameNumbers { get; set; } = [];
    public List<Language> Languages { get; set; } = [];
    public string? ReleaseTokens { get; set; }
    public bool IsDaily { get; set; }
    public bool IsAbsoluteNumbering { get; set; }
    public bool IsPossibleSpecialGame { get; set; }
    public bool IsPossibleSceneSeasonSpecial { get; set; }
    public bool Special { get; set; }
}

public class ParsedEpisodeInfoResource : ParsedGameInfoResource
{
}

public static class ParsedGameInfoResourceMapper
{
    public static ParsedEpisodeInfoResource? ToResource(this ParsedGameInfo? parsedGameInfo)
    {
        if (parsedGameInfo == null)
        {
            return null;
        }

        return new ParsedEpisodeInfoResource
        {
            ReleaseTitle = parsedGameInfo.ReleaseTitle,
            PlatformTitle = parsedGameInfo.SeriesTitle,
            PlatformTitleInfo = parsedGameInfo.SeriesTitleInfo,
            Quality = parsedGameInfo.Quality,
            ReleaseGroup = parsedGameInfo.ReleaseGroup,
            ReleaseHash = parsedGameInfo.ReleaseHash,
            FullSeason = parsedGameInfo.FullSeason,
            IsPartialSeason = parsedGameInfo.IsPartialSeason,
            IsMultiSeason = parsedGameInfo.IsMultiSeason,
            IsSeasonExtra = parsedGameInfo.IsSeasonExtra,
            SeasonNumber = parsedGameInfo.SeasonNumber,
            SeasonNumbers = parsedGameInfo.SeasonNumbers,
            SeasonPart = parsedGameInfo.SeasonPart,
            ReleaseDate = parsedGameInfo.ReleaseDate,
            GameNumbers = parsedGameInfo.EpisodeNumbers,
            AbsoluteGameNumbers = parsedGameInfo.AbsoluteEpisodeNumbers,
            SpecialAbsoluteGameNumbers = parsedGameInfo.SpecialAbsoluteEpisodeNumbers,
            Languages = parsedGameInfo.Languages,
            ReleaseTokens = parsedGameInfo.ReleaseTokens,
            IsDaily = parsedGameInfo.IsDaily,
            IsAbsoluteNumbering = parsedGameInfo.IsAbsoluteNumbering,
            IsPossibleSpecialGame = parsedGameInfo.IsPossibleSpecialEpisode,
            IsPossibleSceneSeasonSpecial = parsedGameInfo.IsPossibleSceneSeasonSpecial,
            Special = parsedGameInfo.Special,
        };
    }
}
