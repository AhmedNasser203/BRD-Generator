using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Singleton that manages Server-Sent Event channels per user.
/// Replaces SignalR for server → client push notifications.
/// Each SSE connection gets its own bounded Channel so multiple
/// browser tabs per user are fully supported.
/// </summary>
public class SseConnectionManager
{
    // connectionId → bounded channel
    private readonly ConcurrentDictionary<string, Channel<string>> _channels = new();
    // userId → { connectionId → true }
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, bool>> _userConns = new();

    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Register a new SSE connection for the given user.
    /// Returns the connectionId and a ChannelReader to stream from.
    /// </summary>
    public (string connectionId, ChannelReader<string> reader) Subscribe(string userId)
    {
        var connId = Guid.NewGuid().ToString("N");
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(200)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        _channels[connId] = channel;
        _userConns.GetOrAdd(userId, _ => new ConcurrentDictionary<string, bool>())[connId] = true;
        return (connId, channel.Reader);
    }

    /// <summary>
    /// Unsubscribe and close the channel when the SSE request ends.
    /// </summary>
    public void Unsubscribe(string userId, string connectionId)
    {
        if (_channels.TryRemove(connectionId, out var ch))
            ch.Writer.TryComplete();

        if (_userConns.TryGetValue(userId, out var conns))
        {
            conns.TryRemove(connectionId, out _);
            if (conns.IsEmpty) _userConns.TryRemove(userId, out _);
        }
    }

    /// <summary>
    /// Push an SSE event to all active connections for the specified user.
    /// </summary>
    public void Push(string userId, string eventType, object data)
    {
        if (!_userConns.TryGetValue(userId, out var conns)) return;
        var msg = BuildMessage(eventType, data);
        foreach (var connId in conns.Keys)
        {
            if (_channels.TryGetValue(connId, out var ch))
                ch.Writer.TryWrite(msg);
        }
    }

    /// <summary>
    /// Broadcast an SSE event to all connected users.
    /// </summary>
    public void PushToAll(string eventType, object data)
    {
        var msg = BuildMessage(eventType, data);
        foreach (var ch in _channels.Values)
            ch.Writer.TryWrite(msg);
    }

    private static string BuildMessage(string eventType, object data)
    {
        var json = JsonSerializer.Serialize(data, _json);
        return $"event: {eventType}\ndata: {json}\n\n";
    }
}
