using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests
{
    [TestFixture]
    public class PlatformTitleSlugValidatorFixture : CoreTest<SeriesTitleSlugValidator>
    {
        private List<Platform> _series;
        private TestValidator<Platform> _validator;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateListOfSize(1)
                                     .Build()
                                     .ToList();

            _validator = new TestValidator<Platform>
                            {
                                v => v.RuleFor(s => s.TitleSlug).SetValidator(Subject)
                            };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetAllSeries())
                  .Returns(_series);
        }

        [Test]
        public void should_not_be_valid_if_there_is_an_existing_series_with_the_same_title_slug()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Id = 100)
                                        .With(s => s.TitleSlug = _series.First().TitleSlug)
                                        .Build();

            _validator.Validate(series).IsValid.Should().BeFalse();
        }

        [Test]
        public void should_be_valid_if_there_is_not_an_existing_series_with_the_same_title_slug()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.TitleSlug = "MyTitleSlug")
                                        .Build();

            _validator.Validate(series).IsValid.Should().BeTrue();
        }

        [Test]
        public void should_be_valid_if_there_is_an_existing_series_with_a_null_title_slug()
        {
            _series.First().TitleSlug = null;

            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.TitleSlug = "MyTitleSlug")
                                        .Build();

            _validator.Validate(series).IsValid.Should().BeTrue();
        }

        [Test]
        public void should_be_valid_when_updating_an_existing_series()
        {
            _validator.Validate(_series.First().JsonClone()).IsValid.Should().BeTrue();
        }
    }
}
