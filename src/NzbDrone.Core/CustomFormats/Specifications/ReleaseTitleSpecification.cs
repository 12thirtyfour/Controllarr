namespace NzbDrone.Core.CustomFormats
{
    public class ReleaseTitleSpecification : RegexSpecificationBase
    {
        public override int Order => 1;
        public override string ImplementationName => "Release Title";
        public override string InfoLink => "https://github.com/12thirtyfour/Controllarr/wiki/Settings#custom-formats";

        protected override bool IsSatisfiedByWithoutNegate(CustomFormatInput input)
        {
            return MatchString(input.EpisodeInfo?.ReleaseTitle) || MatchString(input.Filename);
        }
    }
}
