using System.Text.Json;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.LLM;

public sealed class LlmExplanationGenerator(
    OpenAIClient llmClient,
    IExplainabilityTracer tracer) : IExplanationGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<EpistemicExplanation> GenerateAsync(
        EpistemicState state,
        ParticipantId participant,
        DialoguePlan? plan = null,
        IReadOnlyList<DialogueGoal>? goals = null)
    {
        // Aggregate facts from all participants (group view)
        var allFacts = state.Participants.Values
            .SelectMany(p => p.GetFacts(EpistemicLayer.SystemKnowledge))
            .GroupBy(f => f.Proposition.Id)
            .Select(g => g.First())
            .ToList();

        var factsCertain = FormatFacts(allFacts.Where(f => f.Confidence == ConfidenceLevel.Certain));
        var factsLikely = FormatFacts(allFacts.Where(f => f.Confidence == ConfidenceLevel.Likely));
        var factsUnsure = FormatFacts(allFacts.Where(f => f.Confidence is ConfidenceLevel.Unsure or ConfidenceLevel.Unlikely));

        var commonFacts = state.Participants.Values
            .SelectMany(p => p.GetFacts(EpistemicLayer.ConfirmedCommon))
            .GroupBy(f => f.Proposition.Id)
            .Select(g => g.First())
            .ToList();
        var confirmedCommon = FormatFacts(commonFacts);

        var unmetGoals = goals is { Count: > 0 }
            ? string.Join(", ", goals.Where(g => !g.IsAchieved).Select(g => g.TargetProposition.Content))
            : "none";

        var planDesc = plan is not null ? $"{plan.Action} — {plan.Reasoning}" : "none";

        var systemPrompt = """
            You are explaining the epistemic state of a dialogue system in natural language,
            similar to Claude's thinking blocks.
            Generate a brief reasoning trace as if you are the system thinking out loud.
            Reply ONLY with valid JSON, no markdown.
            """;

        var userPrompt = $$"""
            Current state:
            - Confident knowledge: {{factsCertain}}
            - Likely beliefs: {{factsLikely}}
            - Uncertain: {{factsUnsure}}
            - Common knowledge with user: {{confirmedCommon}}

            Active goals (unmet): {{unmetGoals}}
            Current plan: {{planDesc}}

            Reply with JSON:
            {
              "summary": "one sentence overview",
              "reasoningChain": "natural reasoning trace 2-4 sentences in first person",
              "keyFacts": ["most important fact 1", "..."],
              "gaps": ["what I don't know yet"],
              "confidenceAssessment": "how confident I am overall"
            }
            """;

        try
        {
            var response = await llmClient.CompleteAsync(systemPrompt, userPrompt);

            var start = response.IndexOf('{');
            var end = response.LastIndexOf('}');
            if (start < 0 || end < 0)
                return Fallback("Failed to parse explanation JSON");

            var json = response[start..(end + 1)];
            var dto = JsonSerializer.Deserialize<ExplanationDto>(json, JsonOptions);
            if (dto is null)
                return Fallback("Null deserialization result");

            var explanation = new EpistemicExplanation(
                dto.Summary ?? "",
                dto.ReasoningChain ?? "",
                dto.KeyFacts ?? [],
                dto.Gaps ?? [],
                dto.ConfidenceAssessment ?? "");

            tracer.LogEvent("ExplanationGenerator", $"Summary: {explanation.Summary}");
            return explanation;
        }
        catch (Exception ex)
        {
            tracer.LogEvent("ExplanationGenerator", $"Error: {ex.Message}");
            return Fallback(ex.Message);
        }
    }

    private static string FormatFacts(IEnumerable<Fact> facts)
    {
        var list = facts.Take(5).Select(f => f.Proposition.Content).ToList();
        return list.Count > 0 ? string.Join("; ", list) : "(none)";
    }

    private static EpistemicExplanation Fallback(string reason) =>
        new("Unable to generate explanation", reason, [], [], "unknown");

    private sealed record ExplanationDto(
        string? Summary,
        string? ReasoningChain,
        List<string>? KeyFacts,
        List<string>? Gaps,
        string? ConfidenceAssessment);
}
