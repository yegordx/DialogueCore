using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Storage;

public interface ISessionStore
{
    Task SaveStateAsync(string sessionId, EpistemicState state);
    Task<EpistemicState?> LoadStateAsync(string sessionId);
    Task<List<string>> ListSessionsAsync();
    Task DeleteSessionAsync(string sessionId);
}
