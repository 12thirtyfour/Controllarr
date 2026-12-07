using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.Notifications
{
    public class PlatformAddMessage
    {
        public string Message { get; set; }
        public Platform Series { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
