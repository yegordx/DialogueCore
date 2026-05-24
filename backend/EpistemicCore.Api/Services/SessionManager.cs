using EpistemicCore.Core.Models;
using EpistemicCore.Core.Pipeline;

namespace EpistemicCore.Api.Services;

public sealed class SessionContext
{
    public required EpistemicState State { get; set; }
    public required UnifiedPipeline Pipeline { get; init; }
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
