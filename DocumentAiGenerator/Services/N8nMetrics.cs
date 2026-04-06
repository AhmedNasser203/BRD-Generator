// ======================================================
// Enhanced Error Handling and Improvements
// ======================================================

namespace DocumentAiGenerator.Services
{
    public class N8nMetrics
    {
        public string Operation { get; set; } = string.Empty;
        public int TotalCalls { get; set; }
        public int SuccessfulCalls { get; set; }
        public int FailedCalls { get; set; }
        public TimeSpan TotalDuration { get; set; }
        public TimeSpan MinDuration { get; set; }
        public TimeSpan MaxDuration { get; set; }
        public double SuccessRate => TotalCalls > 0 ? (double)SuccessfulCalls / TotalCalls * 100 : 0;
        public double AverageDuration => TotalCalls > 0 ? TotalDuration.TotalMilliseconds / TotalCalls : 0;
    }
}