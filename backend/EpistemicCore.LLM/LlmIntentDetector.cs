using System.Text.Json;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.LLM;

public sealed class LlmIntentDetector(OpenAIClient client, IExplainabilityTracer tracer) : IIntentDetector
{
    public async Task<IntentDetectionResult> DetectAsync(
        string userMessage,
        EpistemicState state,
        IReadOnlyList<GoalGroup> currentGroups)
    {
        var activeIntents = currentGroups
            .Where(g => !g.IsComplete && !g.IsPaused)
            .Select(g => $"{g.GroupId}: {g.IntentDescription}");
        var intentsStr = string.Join("; ", activeIntents);
        if (string.IsNullOrEmpty(intentsStr)) intentsStr = "none";

        var systemPrompt = """
            You are a dialogue intent analyzer. Analyze the user message in context.
            Casual messages (greetings, small talk, one-word answers, confirmations) — always return newIntentDetected=false.
            Only detect NEW intent when user clearly starts planning, learning, problem-solving, or decision-making that requires structured goal-pursuit.

            CRITICAL ANTI-DUPLICATION RULE:
            Before declaring newIntentDetected=true, check if the user message is related to ANY active intent.
            If even loosely related (talks about same domain like 'trip', 'travel', 'Japan' for a trip planning intent),
            set newIntentDetected=false.
            Only declare new intent when user EXPLICITLY introduces a completely different topic with a clear marker
            like 'also', 'by the way', 'switching topics', 'one more thing'.

            Reply ONLY with JSON, no markdown.
            """;

        var userPrompt = $$"""
            Current active intents: {{intentsStr}}
            User message: {{userMessage}}

            Determine:
            1. Does user express NEW intent requiring structured goal-pursuit?
            2. If there are active intents, did user shift to a different one?

            Reply with JSON:
            {
              "newIntentDetected": bool,
              "intentDescription": "string or null",
              "topicShifted": bool,
              "shiftedToGroupId": "groupId or null"
            }
            """;

        try
        {
            var response = await client.CompleteAsync(systemPrompt, userPrompt);

            var start = response.IndexOf('{');
            var end = response.LastIndexOf('}');
            if (start < 0 || end < 0)
                return new IntentDetectionResult(false, null, false, null);

            var json = response[start..(end + 1)];
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var newIntent = root.TryGetProperty("newIntentDetected", out var ni) && ni.GetBoolean();
            var intentDesc = root.TryGetProperty("intentDescription", out var id) ? id.GetString() : null;
            var topicShifted = root.TryGetProperty("topicShifted", out var ts) && ts.GetBoolean();
            var shiftedTo = root.TryGetProperty("shiftedToGroupId", out var sg) ? sg.GetString() : null;

            tracer.LogEvent("IntentDetector",
                $"newIntent={newIntent}, desc='{intentDesc}', topicShifted={topicShifted}, shiftedTo='{shiftedTo}'");

            return new IntentDetectionResult(newIntent, intentDesc, topicShifted, shiftedTo);
        }
        catch (Exception ex)
        {
            tracer.LogEvent("IntentDetector", $"Detection failed: {ex.Message}");
            return new IntentDetectionResult(false, null, false, null);
        }
    }
}
