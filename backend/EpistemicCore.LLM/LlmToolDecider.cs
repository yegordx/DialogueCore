using System.Text.Json;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Planning;
using EpistemicCore.LLM.Tools;

namespace EpistemicCore.LLM;

public sealed class LlmToolDecider(OpenAIClient client, ToolRegistry registry, IExplainabilityTracer tracer) : IToolDecider
{
    public async Task<ToolDecision> DecideAsync(EpistemicState state, DialoguePlan plan, string userMessage)
    {
        var tools = registry.AvailableTools;
        if (tools.Count == 0)
            return new ToolDecision(false, null, null, "No tools available");

        var toolList = string.Join("\n", tools.Select(t => $"- {t.Name}: {t.Description}"));

        var systemPrompt = $$"""
            You are a tool-use decision engine. Given a dialogue plan and user message, decide if a tool should be used.

            Available tools:
            {{toolList}}

            The current dialogue action is: {{plan.Action}}
            The dialogue reasoning is: {{plan.Reasoning}}

            Respond with JSON only:
            {
              "shouldUseTool": true/false,
              "toolName": "tool_name or null",
              "query": "search query or null",
              "reasoning": "why or why not"
            }

            Use 'web_search' when:
            - User asks for current/factual information (prices, schedules, requirements, recommendations)
            - User asks 'where to buy', 'how much', 'how to book', 'what websites'
            - System needs to provide specific external information to fulfill a goal
            - Goal involves practical information system doesn't know (visa requirements, booking sites, prices)

            Do NOT use tools for: greetings, clarifications, confirmations, or when the epistemic state already contains the needed information.
            """;

        var userPrompt = $"User message: {userMessage}";

        try
        {
            var response = await client.CompleteAsync(systemPrompt, userPrompt);

            var start = response.IndexOf('{');
            var end = response.LastIndexOf('}');
            if (start < 0 || end < 0)
                return new ToolDecision(false, null, null, "Failed to parse tool decision");

            var json = response[start..(end + 1)];
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var shouldUse = root.TryGetProperty("shouldUseTool", out var su) && su.GetBoolean();
            var toolName = root.TryGetProperty("toolName", out var tn) ? tn.GetString() : null;
            var query = root.TryGetProperty("query", out var q) ? q.GetString() : null;
            var reasoning = root.TryGetProperty("reasoning", out var r) ? r.GetString() : null;

            tracer.LogEvent("ToolDecide", $"ShouldUse={shouldUse}, Tool={toolName}, Reasoning={reasoning}");

            return new ToolDecision(shouldUse, toolName, query, reasoning);
        }
        catch (Exception ex)
        {
            tracer.LogEvent("ToolDecide", $"Error: {ex.Message}");
            return new ToolDecision(false, null, null, $"Decision failed: {ex.Message}");
        }
    }
}
