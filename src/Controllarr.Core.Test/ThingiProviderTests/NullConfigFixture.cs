using Controllarr.Core.Test.Framework;
using Controllarr.Core.ThingiProvider;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.ThingiProviderTests
{
    [TestFixture]
    public class NullConfigFixture : CoreTest<NullConfig>
    {
        [Test]
        public void should_be_valid()
        {
            Subject.Validate().IsValid.Should().BeTrue();
        }
    }
}
