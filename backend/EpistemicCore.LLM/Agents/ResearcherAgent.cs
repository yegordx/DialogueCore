using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.LLM.Agents;

public sealed class ResearcherAgent(
    ParticipantId id,
    IExplainabilityTracer tracer,
    IToolRegistry toolRegistry,
    OpenAIClient llmClient) : AgentBase(id, AgentRole.Researcher, "Gathers factual information from external sources and shares findings", tracer)
{
    public override async Task<AgentTurnResult> ProcessTurnAsync(
        EpistemicState sharedState,
        IReadOnlyList<IEvent> recentEvents,
        string? directQuery = null)
    {
        Tracer.LogEvent($"Agent:{Id}", "Researcher analyzing knowledge gaps");

        // Skip search for personal introductions and conversational messages
        if (directQuery is not null)
        {
            var lower = directQuery.ToLowerInvariant();
            var personalIntroPatterns = new[]
            {
                "my name is", "i live in", "i'm from", "i am from",
                "i'm based", "i work as", "how are you", "hello", "hi "
            };
            if (personalIntroPatterns.Any(p => lower.Contains(p)))
            {
                Tracer.LogEvent($"Agent:{Id}", "Skipping search — personal/conversational input doesn't require research");
                return new AgentTurnResult([], null, AnalyzeOwnState(sharedState));
            }
        }

        if (!toolRegistry.HasTool("web_search"))
        {
            Tracer.LogEvent($"Agent:{Id}", "Skipping search — no web_search tool registered (TAVILY_API_KEY not set)");
            return new AgentTurnResult([], null, AnalyzeOwnState(sharedState));
        }

        var report = AnalyzeOwnState(sharedState);
        var producedEvents = new List<IEvent>();

        var decision = await AgentMetacognitionHelper.DecideNextActionAsync(this, sharedState, llmClient, Tracer,
            $"User asked: {directQuery}. What should you research?");

        if (decision.Trim().Equals("skip", StringComparison.OrdinalIgnoreCase))
        {
            Tracer.LogEvent($"Agent:{Id}", "Metacognition decided: skip research this turn");
            return new AgentTurnResult(producedEvents, null, report);
        }

        var searchQuery = directQuery ?? decision;
        Tracer.LogEvent($"Agent:{Id}", $"Searching: '{searchQuery}'");
        var toolResult = await toolRegistry.ExecuteAsync("web_search", searchQuery);

        if (toolResult is { Success: true })
        {
            var prop = new Proposition($"research_{Id}_{DateTime.UtcNow.Ticks}", toolResult.Content);
            var fact = new Fact(prop, FactSource.Tool, DateTime.UtcNow, toolResult.Confidence, FactStatus.Knowledge, []);

            var audience = sharedState.Participants.Keys.ToList();
            var announcement = new PublicAnnouncementEvent(Guid.NewGuid(), DateTime.UtcNow, Id, fact, audience);
            producedEvents.Add(announcement);

            Tracer.LogEvent($"Agent:{Id}", $"Research result stored, announced to {audience.Count} participants");
        }

        return new AgentTurnResult(producedEvents, toolResult?.Content, report with
        {
            Reasoning = $"Searched '{searchQuery}', found: {(toolResult?.Success == true ? "success" : "no results")}"
        });
    }
}
