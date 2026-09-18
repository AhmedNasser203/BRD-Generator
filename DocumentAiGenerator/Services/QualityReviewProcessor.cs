namespace DocumentAiGenerator.Services;

/// <summary>
/// Runs the automatic quality review that accompanies document generation in the background, so exporting a file
/// never waits on the review model. Same fire-and-forget pattern as <see cref="SectionBuildProcessor"/>.
/// </summary>
public class QualityReviewProcessor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<QualityReviewProcessor> _logger;

    public QualityReviewProcessor(IServiceScopeFactory scopeFactory, ILogger<QualityReviewProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public void Start(string sessionId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IQualityAnalysisService>().RunReviewAsync(sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Automatic quality review failed for session {SessionId}", sessionId);
            }
        });
    }
}
