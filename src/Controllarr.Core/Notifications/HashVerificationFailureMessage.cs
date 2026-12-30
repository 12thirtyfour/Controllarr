namespace Controllarr.Core.Notifications
{
    public class HashVerificationFailureMessage
    {
        public string Message { get; set; }
        public string FilePath { get; set; }
        public string ExpectedHash { get; set; }
        public string ActualHash { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
