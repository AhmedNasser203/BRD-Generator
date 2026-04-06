namespace DocumentAiGenerator.Models.Extensions
{
    // Models/Extensions/ChatExtensions.cs
    public static class ChatExtensions
    {
        public static string GetRelativeTime(this DateTime dateTime)
        {
            var timeSpan = DateTime.UtcNow - dateTime;

            return timeSpan switch
            {
                { TotalMinutes: < 1 } => "الآن",
                { TotalMinutes: < 60 } => $"{(int)timeSpan.TotalMinutes} دقيقة",
                { TotalHours: < 24 } => $"{(int)timeSpan.TotalHours} ساعة",
                { TotalDays: < 7 } => $"{(int)timeSpan.TotalDays} يوم",
                { TotalDays: < 30 } => $"{(int)(timeSpan.TotalDays / 7)} أسبوع",
                { TotalDays: < 365 } => $"{(int)(timeSpan.TotalDays / 30)} شهر",
                _ => $"{(int)(timeSpan.TotalDays / 365)} سنة"
            };
        }

        public static string TruncateMessage(this string message, int maxLength = 50)
        {
            if (string.IsNullOrEmpty(message) || message.Length <= maxLength)
                return message;

            return message.Substring(0, maxLength) + "...";
        }
    }
}
