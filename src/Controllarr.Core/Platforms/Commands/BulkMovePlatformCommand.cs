using System;
using System.Collections.Generic;
using Controllarr.Core.Messaging.Commands;

namespace Controllarr.Core.Platforms.Commands
{
    public class BulkMovePlatformCommand : Command
    {
        public List<BulkMovePlatform> Series { get; set; }
        public string DestinationRootFolder { get; set; }

        public override bool SendUpdatesToClient => true;
        public override bool RequiresDiskAccess => true;
    }

    public class BulkMovePlatform : IEquatable<BulkMovePlatform>
    {
        public int PlatformId { get; set; }
        public string SourcePath { get; set; }

        public bool Equals(BulkMovePlatform other)
        {
            if (other == null)
            {
                return false;
            }

            return PlatformId.Equals(other.PlatformId);
        }

        public override bool Equals(object obj)
        {
            if (obj == null)
            {
                return false;
            }

            if (obj.GetType() != GetType())
            {
                return false;
            }

            return PlatformId.Equals(((BulkMovePlatform)obj).PlatformId);
        }

        public override int GetHashCode()
        {
            return PlatformId.GetHashCode();
        }
    }
}
