using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using FluentValidation.Results;

namespace Controllarr.Core.Organizer
{
    public interface IFilenameValidationService
    {
        ValidationFailure ValidateStandardFilename(SampleResult sampleResult);
        ValidationFailure ValidateDailyFilename(SampleResult sampleResult);
        ValidationFailure ValidateAnimeFilename(SampleResult sampleResult);
    }

    public class FileNameValidationService : IFilenameValidationService
    {
        private const string ERROR_MESSAGE = "Produces invalid file names";

        public ValidationFailure ValidateStandardFilename(SampleResult sampleResult)
        {
            var validationFailure = new ValidationFailure("StandardGameFormat", ERROR_MESSAGE);
            var parsedGameInfo = sampleResult.FileName.Contains(Path.DirectorySeparatorChar)
                ? Parser.Parser.ParsePath(sampleResult.FileName)
                : Parser.Parser.ParseTitle(sampleResult.FileName);

            if (parsedGameInfo == null)
            {
                return validationFailure;
            }

            if (!ValidateSeasonAndEpisodeNumbers(sampleResult.Episodes, parsedGameInfo))
            {
                return validationFailure;
            }

            return null;
        }

        public ValidationFailure ValidateDailyFilename(SampleResult sampleResult)
        {
            var validationFailure = new ValidationFailure("DailyGameFormat", ERROR_MESSAGE);
            var parsedGameInfo = sampleResult.FileName.Contains(Path.DirectorySeparatorChar)
                ? Parser.Parser.ParsePath(sampleResult.FileName)
                : Parser.Parser.ParseTitle(sampleResult.FileName);

            if (parsedGameInfo == null)
            {
                return validationFailure;
            }

            if (parsedGameInfo.IsDaily)
            {
                if (!parsedGameInfo.ReleaseDate.Equals(sampleResult.Episodes.Single().ReleaseDate))
                {
                    return validationFailure;
                }

                return null;
            }

            if (!ValidateSeasonAndEpisodeNumbers(sampleResult.Episodes, parsedGameInfo))
            {
                return validationFailure;
            }

            return null;
        }

        public ValidationFailure ValidateAnimeFilename(SampleResult sampleResult)
        {
            var validationFailure = new ValidationFailure("AnimeGameFormat", ERROR_MESSAGE);
            var parsedGameInfo = sampleResult.FileName.Contains(Path.DirectorySeparatorChar)
                ? Parser.Parser.ParsePath(sampleResult.FileName)
                : Parser.Parser.ParseTitle(sampleResult.FileName);

            if (parsedGameInfo == null)
            {
                return validationFailure;
            }

            if (parsedGameInfo.AbsoluteEpisodeNumbers.Any())
            {
                if (!parsedGameInfo.AbsoluteEpisodeNumbers.First().Equals(sampleResult.Episodes.First().AbsoluteGameNumber))
                {
                    return validationFailure;
                }

                return null;
            }

            if (!ValidateSeasonAndEpisodeNumbers(sampleResult.Episodes, parsedGameInfo))
            {
                return validationFailure;
            }

            return null;
        }

        private bool ValidateSeasonAndEpisodeNumbers(List<Game> episodes, ParsedGameInfo parsedGameInfo)
        {
            if (!parsedGameInfo.SeasonNumbers.Contains(episodes.First().RegionNumber) ||
                !parsedGameInfo.EpisodeNumbers.OrderBy(e => e).SequenceEqual(episodes.Select(e => e.GameNumber).OrderBy(e => e)))
            {
                return false;
            }

            return true;
        }
    }
}
