using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.Core.Agents;

public interface IAgent
{
    ParticipantId Id { get; }
    AgentRole Role { get; }
    string Description { get; }

    Task<AgentTurnResult> ProcessTurnAsync(
        EpistemicState sharedState,
        IReadOnlyList<IEvent> recentEvents,
        string? directQuery = null);
}

public sealed record AgentTurnResult(
    List<IEvent> ProducedEvents,
    string? MessageToGroup,
    MetacognitiveReport? Metacognition,
    EpistemicExplanation? Explanation = null);

public sealed record MetacognitiveReport(
    List<string> ConfidentlyKnown,
    List<string> UncertainlyKnown,
    List<string> KnowledgeGaps,
    string Reasoning);

public sealed record MultiAgentTurnResult(
    EpistemicState UpdatedState,
    string UserReply,
    Dictionary<ParticipantId, AgentTurnResult> AgentResults,
    CommonKnowledgeReport CommonKnowledge,
    DistributedKnowledgeReport DistributedKnowledge,
    InferenceResult Inference,
    List<TraceEntry> Trace);
