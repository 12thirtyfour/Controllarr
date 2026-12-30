using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.MetadataSource;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MetadataSource
{
    [TestFixture]
    public class SearchPlatformComparerFixture : CoreTest
    {
        private List<Platform> _series;

        [SetUp]
        public void Setup()
        {
            _series = new List<Platform>();
        }

        private void WithSeries(string title)
        {
            _series.Add(new Platform { Title = title });
        }

        [Test]
        public void should_prefer_the_walking_dead_over_talking_dead_when_searching_for_the_walking_dead()
        {
            WithSeries("Talking Dead");
            WithSeries("The Walking Dead");

            _series.Sort(new SearchPlatformComparer("the walking dead"));

            _series.First().Title.Should().Be("The Walking Dead");
        }

        [Test]
        public void should_prefer_the_walking_dead_over_talking_dead_when_searching_for_walking_dead()
        {
            WithSeries("Talking Dead");
            WithSeries("The Walking Dead");

            _series.Sort(new SearchPlatformComparer("walking dead"));

            _series.First().Title.Should().Be("The Walking Dead");
        }

        [Test]
        public void should_prefer_blacklist_over_the_blacklist_when_searching_for_blacklist()
        {
            WithSeries("The Blacklist");
            WithSeries("Blacklist");

            _series.Sort(new SearchPlatformComparer("blacklist"));

            _series.First().Title.Should().Be("Blacklist");
        }

        [Test]
        public void should_prefer_the_blacklist_over_blacklist_when_searching_for_the_blacklist()
        {
            WithSeries("Blacklist");
            WithSeries("The Blacklist");

            _series.Sort(new SearchPlatformComparer("the blacklist"));

            _series.First().Title.Should().Be("The Blacklist");
        }
    }
}
