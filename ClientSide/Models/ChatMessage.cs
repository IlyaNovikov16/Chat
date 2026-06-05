namespace ClientSide.Models  
{
    public class ChatMessage
    {
        public string Type { get; set; } = "Text";   
        public string Sender { get; set; } = "";
        public string To { get; set; } = "";
        public string Content { get; set; } = "";
        public byte[] Data { get; set; }
        public string FileName { get; set; }
    }
}