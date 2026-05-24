using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.LLM.Agents;

public sealed class CriticAgent(
    ParticipantId id,
    IExplainabilityTracer tracer,
    IContradictionDetector contradictionDetector,
    OpenAIClient llmClient) : AgentBase(id, AgentRole.Critic, "Evaluates the reliability of information and detects contradictions", tracer)
{
    public override async Task<AgentTurnResult> ProcessTurnAsync(
        EpistemicState sharedState,
        IReadOnlyList<IEvent> recentEvents,
        string? directQuery = null)
    {
        Tracer.LogEvent($"Agent:{Id}", "Critic evaluating recent events");

        var producedEvents = new List<IEvent>();

        var decision = await AgentMetacognitionHelper.DecideNextActionAsync(this, sharedState, llmClient, Tracer,
            $"Context: {directQuery}. What should the Critic focus on checking?");

        Tracer.LogEvent($"Agent:{Id}", $"Metacognitive focus: {decision[..Math.Min(80, decision.Length)]}");

        foreach (var @event in recentEvents)
        {
            if (@event is not PublicAnnouncementEvent ann) continue;

            foreach (var participantId in sharedState.Participants.Keys)
            {
                var contradiction = await contradictionDetector.DetectAsync(sharedState, participantId, ann.Fact);
                if (contradiction is null) continue;

                Tracer.LogEvent($"Agent:{Id}",
                    $"Contradiction found: '{contradiction.ExistingFact.Proposition.Id}' vs '{contradiction.IncomingFact.Proposition.Id}'");

                var contradictionEvent = new ContradictionDetectedEvent(
                    Guid.NewGuid(), DateTime.UtcNow, Id,
                    contradiction.ExistingFact, contradiction.IncomingFact);
                producedEvents.Add(contradictionEvent);

                var uncertainEvent = new UncertaintyExpressionEvent(
                    Guid.NewGuid(), DateTime.UtcNow, Id,
                    ann.Fact.Proposition, ConfidenceLevel.Unsure);
                producedEvents.Add(uncertainEvent);
            }
        }

        foreach (var participantState in sharedState.Participants.Values)
        {
            var uncertainFacts = participantState
                .GetFacts(EpistemicLayer.SystemKnowledge)
                .Where(f => f.Confidence is ConfidenceLevel.Unsure or ConfidenceLevel.Unlikely)
                .ToList();

            foreach (var fact in uncertainFacts)
                Tracer.LogEvent($"Agent:{Id}", $"Flagged uncertain: '{fact.Proposition.Id}' ({fact.Confidence})");
        }

        var report = AnalyzeOwnState(sharedState);
        var message = producedEvents.Count > 0
            ? $"Detected {producedEvents.Count} issues (contradictions/uncertainty)"
            : "No contradictions or reliability issues found";

        Tracer.LogEvent($"Agent:{Id}", message);
        return new AgentTurnResult(producedEvents, message, report);
    }
}
