namespace DocumentAiGenerator.Models
{
    public class N8nRequest
    {
        public string SessionId { get; set; } = string.Empty;
        public string UserMessage { get; set; } = string.Empty;
    }



    

    public class SendMessageRequest
    {
        public string SessionId { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
    }
}





