using EpistemicCore.Core.Models;
using EpistemicCore.Core.Pipeline;

namespace EpistemicCore.Api.Services;

public sealed class SessionContext
{
    public required EpistemicState State { get; set; }
    public required UnifiedPipeline Pipeline { get; init; }

    /// <summary>One turn at a time per session: a turn reads and replaces State.</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);
}

public sealed class SessionManager
{
    private readonly Dictionary<string, SessionContext> _sessions = new();
    private readonly object _lock = new();

    public void CreateSession(string sessionId, EpistemicState state, UnifiedPipeline pipeline)
    {
        lock (_lock)
        {
            _sessions[sessionId] = new SessionContext { State = state, Pipeline = pipeline };
        }
    }

    /// <summary>Adds the session unless another request restored it first; returns the one kept.</summary>
    public SessionContext GetOrAdd(string sessionId, EpistemicState state, UnifiedPipeline pipeline)
    {
        lock (_lock)
        {
            if (_sessions.TryGetValue(sessionId, out var existing)) return existing;
            var ctx = new SessionContext { State = state, Pipeline = pipeline };
            _sessions[sessionId] = ctx;
            return ctx;
        }
    }

    public SessionContext? GetSession(string sessionId)
    {
        lock (_lock)
        {
            return _sessions.GetValueOrDefault(sessionId);
        }
    }

    public void DeleteSession(string sessionId)
    {
        lock (_lock)
        {
            _sessions.Remove(sessionId);
        }
    }
}
