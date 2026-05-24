using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public interface IDistributedKnowledgeAggregator
{
    Task<DistributedKnowledgeReport> AggregateAsync(
        EpistemicState state,
        IReadOnlyList<ParticipantId> group,
        string? query = null);
}

public sealed record DistributedKnowledgeReport(
    int TotalUniqueFacts,
    Dictionary<ParticipantId, int> FactsPerAgent,
    List<Proposition> AsymmetricKnowledge,
    string Synthesis,
    List<Proposition> ImplicitKnowledge);
