using System.Collections.Concurrent;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Per-session coordination for the conversational builder (006): one chat turn at a time, one build per section,
/// and serialized read-modify-write of Sessions.GatheringState, which chat turns and background builds both update.
/// </summary>
public class ConversationSessionGate
{
    private readonly ConcurrentDictionary<string, byte> _turns = new();
    private readonly ConcurrentDictionary<string, byte> _builds = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _stateLocks = new();

    public bool TryEnterTurn(string sessionId) => _turns.TryAdd(sessionId, 0);

    public void ExitTurn(string sessionId) => _turns.TryRemove(sessionId, out _);

    public bool TryBeginBuild(string sessionId, string sectionCode) => _builds.TryAdd(BuildKey(sessionId, sectionCode), 0);

    public void EndBuild(string sessionId, string sectionCode) => _builds.TryRemove(BuildKey(sessionId, sectionCode), out _);

    public bool IsBuilding(string sessionId, string sectionCode) => _builds.ContainsKey(BuildKey(sessionId, sectionCode));

    public async Task<IDisposable> LockStateAsync(string sessionId, CancellationToken ct = default)
    {
        var semaphore = _stateLocks.GetOrAdd(sessionId, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(ct);
        return new Releaser(semaphore);
    }

    private static string BuildKey(string sessionId, string sectionCode) => $"{sessionId}|{sectionCode.ToUpperInvariant()}";

    private sealed class Releaser : IDisposable
    {
        private readonly SemaphoreSlim _semaphore;
        private int _released;

        public Releaser(SemaphoreSlim semaphore) => _semaphore = semaphore;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) _semaphore.Release();
        }
    }
}
