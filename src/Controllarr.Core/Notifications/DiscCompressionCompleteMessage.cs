namespace Controllarr.Core.Notifications
{
    public class DiscCompressionCompleteMessage
    {
        public string Message { get; set; }
        public string SourcePath { get; set; }
        public string OutputPath { get; set; }
        public string Format { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
