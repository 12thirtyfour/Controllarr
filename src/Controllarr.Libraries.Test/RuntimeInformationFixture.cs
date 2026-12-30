using System.Runtime.InteropServices;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Test.Common;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Libraries.Test
{
    [TestFixture]
    public class RuntimeInformationFixture : TestBase
    {
        [Test]
        public void should_report_correct_osplatform()
        {
            var isWindows = OsInfo.IsWindows;
            var isLinux = OsInfo.IsLinux;
            var isOsx = OsInfo.IsOsx;
            var isBsd = OsInfo.Os == Os.Bsd;

            RuntimeInformation.IsOSPlatform(OSPlatform.Windows).Should().Be(isWindows);
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux).Should().Be(isLinux && !isOsx && !isBsd);
            RuntimeInformation.IsOSPlatform(OSPlatform.OSX).Should().Be(isOsx);
            RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD).Should().Be(isBsd);
        }
    }
}
