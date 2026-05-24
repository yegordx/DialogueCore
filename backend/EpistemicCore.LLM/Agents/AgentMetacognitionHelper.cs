using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.LLM.Agents;

internal static class AgentMetacognitionHelper
{
    public static async Task<string> DecideNextActionAsync(
        AgentBase agent,
        EpistemicState state,
        OpenAIClient llmClient,
        IExplainabilityTracer tracer,
        string roleContext)
    {
        var report = agent.AnalyzeOwnStatePublic(state);

        var prompt = $"""
            You are a {agent.Role} agent.
            Your role: {agent.Description}

            Your current knowledge:
            - Confident: {report.ConfidentlyKnown.Count} facts
            - Uncertain: {report.UncertainlyKnown.Count} facts
            - Gaps you've identified: {string.Join(", ", report.KnowledgeGaps)}

            Context: {roleContext}

            What is the most useful action YOU should take right now in 1-2 sentences?
            If nothing useful — reply 'skip'.
            """;

        var decision = await llmClient.CompleteAsync(
            "You are a self-aware agent reasoning about your own knowledge.", prompt);

        tracer.LogEvent($"Agent:{agent.Id}",
            $"Metacognitive decision: {decision[..Math.Min(120, decision.Length)]}");

        return decision;
    }
}
