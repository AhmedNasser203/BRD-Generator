namespace DocumentAiGenerator.Models
{
   
    // Models/ChatMessage.cs
    public class ChatMessage
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string SessionId { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Sender { get; set; } = string.Empty; // "user" or "assistant"
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public bool IsProcessing { get; set; } = false;
    }

    
}

