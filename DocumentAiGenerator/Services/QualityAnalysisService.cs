using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services
{
    public interface IQualityAnalysisService
    {
        Task<QualityScoreDto?> RunReviewAsync(string sessionId);
        Task<QualityScoreDto?> GetQualityReportAsync(string sessionId);
    }

    public class QualityAnalysisService : IQualityAnalysisService
    {
        private readonly N8nService _n8nService;
        private readonly QualityRepository _qualityRepository;
        private readonly GeneratedDocumentRepository _documentRepository;
        private readonly SseConnectionManager _sseMgr;
        private readonly ILogger<QualityAnalysisService> _logger;

        public QualityAnalysisService(
            N8nService n8nService,
            QualityRepository qualityRepository,
            GeneratedDocumentRepository documentRepository,
            SseConnectionManager sseMgr,
            ILogger<QualityAnalysisService> logger)
        {
            _n8nService = n8nService;
            _qualityRepository = qualityRepository;
            _documentRepository = documentRepository;
            _sseMgr = sseMgr;
            _logger = logger;
        }

        /// <summary>
        /// Trigger full document review via n8n, persist scores (T057).
        /// Emits ReviewStarted / ReviewCompleted SSE events (T059).
        /// </summary>
        public async Task<QualityScoreDto?> RunReviewAsync(string sessionId)
        {
            _logger.LogInformation("Starting quality review for session {SessionId}", sessionId);

            var fields = (await _documentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();
            if (!fields.Any())
            {
                _logger.LogWarning("No fields found for quality review of session {SessionId}", sessionId);
                return null;
            }

            _sseMgr.PushToAll("ReviewStarted", new
            {
                SessionId = sessionId,
                StartedAt = DateTime.UtcNow
            });

            var score = await _n8nService.ReviewDocumentAsync(sessionId, fields);
            if (score == null) return null;

            await _qualityRepository.SaveQualityScoreAsync(score);

            _logger.LogInformation("Quality review completed for session {SessionId}: overall={Score}",
                sessionId, score.OverallScore);

            _sseMgr.PushToAll("ReviewCompleted", new
            {
                SessionId = sessionId,
                OverallScore = score.OverallScore,
                CompletedAt = DateTime.UtcNow
            });

            return score;
        }

        public async Task<QualityScoreDto?> GetQualityReportAsync(string sessionId)
        {
            return await _qualityRepository.GetLatestScoreAsync(sessionId);
        }
    }
}
