using Controllarr.Test.Common;
using NUnit.Framework;

namespace Controllarr.Integration.Test
{
    [SetUpFixture]
    public class GlobalTestSetup
    {
        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            ControllarrRunner.EnsureUiContent();
        }
    }
}
