using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.LLM.Agents;

public sealed class PlannerAgent(
    ParticipantId id,
    IExplainabilityTracer tracer,
    OpenAIClient llmClient) : AgentBase(id, AgentRole.Planner, "Synthesizes plans and decisions based on collected knowledge", tracer)
{
    public override async Task<AgentTurnResult> ProcessTurnAsync(
        EpistemicState sharedState,
        IReadOnlyList<IEvent> recentEvents,
        string? directQuery = null)
    {
        Tracer.LogEvent($"Agent:{Id}", "Planner synthesizing from current state");

        var report = AnalyzeOwnState(sharedState);
        var producedEvents = new List<IEvent>();

        var decision = await AgentMetacognitionHelper.DecideNextActionAsync(this, sharedState, llmClient, Tracer,
            $"Query: {directQuery}. How should you structure the plan?");

        Tracer.LogEvent($"Agent:{Id}", $"Metacognitive plan direction: {decision[..Math.Min(80, decision.Length)]}");

        var knownFacts = sharedState.Participants.Values
            .SelectMany(p => p.GetFacts(EpistemicLayer.SystemKnowledge))
            .Select(f => $"- {f.Proposition.Content} [{f.Confidence}]")
            .ToList();

        if (knownFacts.Count == 0)
        {
            Tracer.LogEvent($"Agent:{Id}", "Insufficient knowledge to synthesize plan");
            return new AgentTurnResult(producedEvents, null, report);
        }

        var systemPrompt = """
            You are a planning agent. Based on collected facts, synthesize a concrete recommendation or next steps.
            Be specific and actionable. Reply in 2-3 sentences max.
            """;

        var userPrompt = $"""
            Known facts:
            {string.Join("\n", knownFacts)}

            Planning direction: {decision}
            Query: {directQuery ?? "What should be the next steps?"}
            """;

        var planText = await llmClient.CompleteAsync(systemPrompt, userPrompt);

        var prop = new Proposition($"plan_{Id}_{DateTime.UtcNow.Ticks}", planText);
        var planFact = new Fact(prop, FactSource.Inferred, DateTime.UtcNow, ConfidenceLevel.Likely, FactStatus.Knowledge, []);
        var audience = sharedState.Participants.Keys.ToList();
        var announcement = new PublicAnnouncementEvent(Guid.NewGuid(), DateTime.UtcNow, Id, planFact, audience);
        producedEvents.Add(announcement);

        Tracer.LogEvent($"Agent:{Id}", $"Synthesized plan: '{planText[..Math.Min(80, planText.Length)]}...'");

        return new AgentTurnResult(producedEvents, planText, report with { Reasoning = "Plan synthesized from known facts" });
    }
}
