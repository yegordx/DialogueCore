using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public interface ICommonKnowledgeTracker
{
    Task<CommonKnowledgeReport> UpdateAsync(
        EpistemicState state,
        IReadOnlyList<ParticipantId> group);
}

public sealed record CommonKnowledgeReport(
    List<Proposition> NewlyCommonKnowledge,
    List<Proposition> CurrentCommonKnowledge,
    int GroupSize);
