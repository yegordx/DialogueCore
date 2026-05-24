using System.Text.Json;
using System.Text.Json.Serialization;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.LLM;

public sealed class GoalGenerator(OpenAIClient client, IExplainabilityTracer tracer) : IGoalGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<List<DialogueGoal>> GenerateGoalsAsync(
        string intentDescription,
        ParticipantId targetParticipant,
        IPredicateOntology ontology)
    {
        tracer.LogEvent("GoalGenerator", $"Generating goals for intent: '{intentDescription}'");

        var ontologyDesc = string.Join("\n", ontology.All.Select(m =>
            $"- {m.Name}({string.Join(", ", m.ArgumentTypes)}) — {m.Description}{(m.IsFunctional ? " [functional]" : "")}"));

        var systemPrompt = $$"""
            Generate dialogue goals as formal epistemic conditions.
            For each goal, specify:
            1. id: short snake_case identifier
            2. description: natural language
            3. predicate_pattern: predicate name + argument pattern (use '?' prefix for unknowns)

            Available predicates:
            {{ontologyDesc}}

            Example for 'plan a trip':
            [
              {
                "id": "trip_destination",
                "description": "Know where user wants to travel",
                "predicate_pattern": { "name": "TravelsToOn", "args": ["user", "?destination", "?date"] }
              },
              {
                "id": "trip_budget",
                "description": "Know user budget for trip",
                "predicate_pattern": { "name": "HasBudget", "args": ["user", "?amount"] }
              }
            ]

            Generate 3-6 goals. Return ONLY valid JSON array, no markdown.
            """;

        string raw;
        try
        {
            raw = await client.CompleteAsync(systemPrompt, intentDescription);
        }
        catch (Exception ex)
        {
            tracer.LogEvent("GoalGenerator", $"LLM call failed: {ex.Message}");
            return [];
        }

        tracer.LogEvent("GoalGenerator", $"LLM raw response: {raw}");

        // Strip markdown fences if present
        var start = raw.IndexOf('[');
        var end = raw.LastIndexOf(']');
        if (start >= 0 && end > start)
            raw = raw[start..(end + 1)];

        List<GoalDto> dtos;
        try
        {
            dtos = JsonSerializer.Deserialize<List<GoalDto>>(raw, JsonOptions) ?? [];
        }
        catch (JsonException ex)
        {
            tracer.LogEvent("GoalGenerator", $"JSON parse failed: {ex.Message} — returning empty list");
            return [];
        }

        var goals = dtos.Select(dto =>
        {
            EpistemicFormula? formalCondition = null;
            if (dto.PredicatePattern is not null)
            {
                formalCondition = BuildFormalCondition(dto.PredicatePattern, targetParticipant);
                tracer.LogEvent("GoalGenerator",
                    $"Goal '{dto.Id}': formal condition = {formalCondition}");
            }
            else
            {
                tracer.LogEvent("GoalGenerator", $"Goal '{dto.Id}' (no predicate pattern): {dto.Description}");
            }

            return new DialogueGoal(
                targetParticipant,
                new Proposition(dto.Id, dto.Description),
                EpistemicLayer.SystemKnowledge,
                formalCondition);
        }).ToList();

        return goals;
    }

    // Builds: ∃var1. ∃var2. Knows(agent, PredicateAtom(P(args)))
    private static EpistemicFormula BuildFormalCondition(PredicatePatternDto pattern, ParticipantId agent)
    {
        var predicate = new Predicate(pattern.Name, pattern.Args);
        EpistemicFormula body = new Knows(agent, new PredicateAtom(predicate));

        // Wrap in existential quantifiers for each ?-variable, innermost first (reverse order)
        var variables = pattern.Args
            .Where(a => a.StartsWith('?'))
            .Select(a => a[1..])  // strip '?'
            .Reverse()
            .ToList();

        foreach (var variable in variables)
            body = new Exists(variable, body);

        return body;
    }

    private sealed record PredicatePatternDto(
        string Name,
        [property: JsonPropertyName("args")] List<string> Args);

    private sealed record GoalDto(
        string Id,
        string Description,
        [property: JsonPropertyName("predicate_pattern")] PredicatePatternDto? PredicatePattern = null);
}
