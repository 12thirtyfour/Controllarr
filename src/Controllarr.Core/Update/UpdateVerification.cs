using System;
using Controllarr.Common.Disk;

namespace Controllarr.Core.Update
{
    public interface IVerifyUpdates
    {
        bool Verify(UpdatePackage updatePackage, string packagePath);
    }

    public class UpdateVerification : IVerifyUpdates
    {
        private readonly IDiskProvider _diskProvider;

        public UpdateVerification(IDiskProvider diskProvider)
        {
            _diskProvider = diskProvider;
        }

        public bool Verify(UpdatePackage updatePackage, string packagePath)
        {
            if (updatePackage == null || !_diskProvider.FileExists(packagePath))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(updatePackage.Hash))
            {
                return _diskProvider.GetFileSize(packagePath) > 0;
            }

            using (var fileStream = _diskProvider.OpenReadStream(packagePath))
            {
                var hash = fileStream.SHA256Hash();

                return hash.Equals(updatePackage.Hash, StringComparison.CurrentCultureIgnoreCase);
            }
        }
    }
}
