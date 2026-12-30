namespace Controllarr.Core.Notifications
{
    public class DatCatalogUpdateMessage
    {
        public string Message { get; set; }
        public string DatName { get; set; }
        public int EntryCount { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
