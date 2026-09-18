namespace DocumentAiGenerator.Services;

/// <summary>
/// Runs section builds for the conversational builder (006) in the background so the chat never waits on the
/// heavy drafting call. Same fire-and-forget pattern as <see cref="BackgroundAiProcessor"/>, with its own DI scope.
/// </summary>
public class SectionBuildProcessor
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConversationSessionGate _gate;
    private readonly ILogger<SectionBuildProcessor> _logger;

    public SectionBuildProcessor(IServiceScopeFactory scopeFactory, ConversationSessionGate gate, ILogger<SectionBuildProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _gate = gate;
        _logger = logger;
    }

    /// <summary>The caller must already hold the build slot (<see cref="ConversationSessionGate.TryBeginBuild"/>).</summary>
    public void Start(string sessionId, string userId, string sectionCode)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ConversationService>().RunBuildAsync(sessionId, userId, sectionCode);
            }
            catch (Exception ex)
            {
                // RunBuildAsync reports its own failures; this only guards scope/DI errors.
                _logger.LogError(ex, "Background build could not run for {SectionCode} in session {SessionId}", sectionCode, sessionId);
                _gate.EndBuild(sessionId, sectionCode);
            }
        });
    }
}
