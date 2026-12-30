using System;
using System.IO;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Core.Validation.Paths;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.ValidationTests
{
    public class SystemFolderValidatorFixture : CoreTest<SystemFolderValidator>
    {
        private TestValidator<Platform> _validator;

        [SetUp]
        public void Setup()
        {
            _validator = new TestValidator<Platform>
                            {
                                v => v.RuleFor(s => s.Path).SetValidator(Subject)
                            };
        }

        [Test]
        public void should_not_be_valid_if_set_to_windows_folder()
        {
            WindowsOnly();

            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Path = Environment.GetFolderPath(Environment.SpecialFolder.Windows))
                                        .Build();

            _validator.Validate(series).IsValid.Should().BeFalse();
        }

        [Test]
        public void should_not_be_valid_if_child_of_windows_folder()
        {
            WindowsOnly();

            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Test"))
                                        .Build();

            _validator.Validate(series).IsValid.Should().BeFalse();
        }

        [Test]
        public void should_not_be_valid_if_set_to_bin_folder()
        {
            PosixOnly();

            var bin = OsInfo.IsOsx ? "/System" : "/bin";
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Path = bin)
                                        .Build();

            _validator.Validate(series).IsValid.Should().BeFalse();
        }

        [Test]
        public void should_not_be_valid_if_child_of_bin_folder()
        {
            PosixOnly();

            var bin = OsInfo.IsOsx ? "/System" : "/bin";
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Path = Path.Combine(bin, "test"))
                                        .Build();

            _validator.Validate(series).IsValid.Should().BeFalse();
        }
    }
}
