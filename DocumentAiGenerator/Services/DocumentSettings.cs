// ======================================================
// Enhanced Error Handling and Improvements
// ======================================================

namespace DocumentAiGenerator.Services
{
    /// <summary>
    /// Document settings configuration
    /// </summary>
    public class DocumentSettings
    {
        public int MaxDocumentSize { get; set; } = 5242880; // 5MB
        public List<string> AllowedFormats { get; set; } = new() { "markdown", "html", "docx" };
        public string DefaultFormat { get; set; } = "markdown";
        public bool EnableCaching { get; set; } = true;
        public int CacheDurationMinutes { get; set; } = 30;
        public int MaxSessionsPerUser { get; set; } = 10;
        public int SessionTimeoutHours { get; set; } = 24;
    }
}