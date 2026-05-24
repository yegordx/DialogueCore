using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;
using EpistemicCore.Core.Pipeline;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.LLM.Agents;

public sealed class CommunicatorAgent(
    ParticipantId id,
    IExplainabilityTracer tracer,
    IResponseGenerator responseGenerator,
    IExplanationGenerator explanationGenerator) : AgentBase(id, AgentRole.Communicator, "Communicates with user and coordinates other agents", tracer)
{
    private readonly List<string> _recentMessages = [];

    public void AddMessage(string message) => _recentMessages.Add(message);

    public override async Task<AgentTurnResult> ProcessTurnAsync(
        EpistemicState sharedState,
        IReadOnlyList<IEvent> recentEvents,
        string? directQuery = null)
    {
        Tracer.LogEvent($"Agent:{Id}", "Communicator generating final response");

        var plan = new DialoguePlan(DialogueAction.RespondNormally, null, "Multi-agent synthesis complete");

        // Explanation first — reflects full state after Researcher/Critic/Planner have contributed
        var explanation = await explanationGenerator.GenerateAsync(sharedState, Id, plan);
        Tracer.LogEvent($"Agent:{Id}", $"Thinking: {explanation.ReasoningChain}");

        var reply = await responseGenerator.GenerateAsync(plan, sharedState, Id, _recentMessages, directQuery ?? "");

        Tracer.LogEvent($"Agent:{Id}", $"Generated reply: '{reply[..Math.Min(80, reply.Length)]}...'");

        var report = AnalyzeOwnState(sharedState);
        return new AgentTurnResult([], reply, report, explanation);
    }
}
