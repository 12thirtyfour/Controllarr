using System;
using System.Collections.Generic;
using Controllarr.Common.EnvironmentInfo;

namespace Controllarr.Common.Disk
{
    public static class SystemFolders
    {
        public static List<string> GetSystemFolders()
        {
            if (OsInfo.IsWindows)
            {
                return new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.Windows) };
            }

            if (OsInfo.IsOsx)
            {
                return new List<string> { "/System" };
            }

            return new List<string>
                   {
                       "/bin",
                       "/boot",
                       "/lib",
                       "/sbin",
                       "/proc",
                       "/usr/bin",
                       "/usr/sbin",
                       "/usr/local/bin",
                       "/usr/local/sbin"
                   };
        }
    }
}
