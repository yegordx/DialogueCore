using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.Core.Agents;

public abstract class AgentBase(
    ParticipantId id,
    AgentRole role,
    string description,
    IExplainabilityTracer tracer) : IAgent
{
    protected readonly IExplainabilityTracer Tracer = tracer;

    public ParticipantId Id { get; } = id;
    public AgentRole Role { get; } = role;
    public string Description { get; } = description;

    public abstract Task<AgentTurnResult> ProcessTurnAsync(
        EpistemicState sharedState,
        IReadOnlyList<IEvent> recentEvents,
        string? directQuery = null);

    public MetacognitiveReport AnalyzeOwnStatePublic(EpistemicState state) => AnalyzeOwnState(state);

    protected MetacognitiveReport AnalyzeOwnState(EpistemicState state)
    {
        if (!state.HasParticipant(Id))
            return new MetacognitiveReport([], [], ["No epistemic state for this agent"], "Agent not yet registered in state");

        var participant = state.GetParticipant(Id);
        var allFacts = participant.GetAllFacts();

        var confidentlyKnown = allFacts
            .Where(f => f.Confidence is ConfidenceLevel.Certain or ConfidenceLevel.Likely)
            .Select(f => $"{f.Proposition.Id}: {f.Proposition.Content}")
            .ToList();

        var uncertainlyKnown = allFacts
            .Where(f => f.Confidence is ConfidenceLevel.Unsure or ConfidenceLevel.Unlikely)
            .Select(f => $"{f.Proposition.Id}({f.Confidence}): {f.Proposition.Content}")
            .ToList();

        // Knowledge gaps: goals with no matching facts
        var knownIds = allFacts.Select(f => f.Proposition.Id).ToHashSet();
        var gaps = new List<string>();

        var systemKnowledge = state.HasParticipant(new ParticipantId("system"))
            ? state.GetParticipant(new ParticipantId("system"))
                .GetFacts(EpistemicLayer.SystemKnowledge)
                .Where(f => !knownIds.Contains(f.Proposition.Id))
                .Select(f => f.Proposition.Id)
            : [];

        gaps.AddRange(systemKnowledge);

        var reasoning = confidentlyKnown.Count > 0
            ? $"Agent knows {confidentlyKnown.Count} facts confidently, {uncertainlyKnown.Count} uncertainly"
            : "Agent has no established knowledge yet";

        return new MetacognitiveReport(confidentlyKnown, uncertainlyKnown, gaps, reasoning);
    }
}
