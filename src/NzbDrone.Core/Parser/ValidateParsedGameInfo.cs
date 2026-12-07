using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.Parser
{
    public static class ValidateParsedGameInfo
    {
        public static bool ValidateForPlatformType(ParsedGameInfo parsedGameInfo, Platform platform, bool warnIfInvalid = true)
        {
            // Date-stamped releases (prototypes, builds, dated collections) are valid for all console platforms.
            return parsedGameInfo != null && platform != null;
        }

        public static bool ValidateForSeriesType(ParsedGameInfo parsedGameInfo, Platform platform, bool warnIfInvalid = true)
        {
            return ValidateForPlatformType(parsedGameInfo, platform, warnIfInvalid);
        }
    }
}
