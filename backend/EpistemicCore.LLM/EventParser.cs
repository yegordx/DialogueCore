using System.Text.Json;
using System.Text.Json.Serialization;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;
using EpistemicCore.Core.Pipeline;

namespace EpistemicCore.LLM;

public sealed class EventParser(
    OpenAIClient client,
    IExplainabilityTracer tracer,
    IPredicateOntology? predicateOntology = null) : IEventParser
{
    private const string SystemPromptTemplate = """
        You are an epistemic event parser. Extract epistemic events from the user message.
        Return ONLY a JSON array. Each element has:
        - type: 'Assert' | 'Confirm' | 'Deny' | 'Question'
        - propositionId: short snake_case identifier (e.g. 'user_likes_coffee')
        - propositionContent: full natural language description
        - confidence: 'Certain' | 'Likely' | 'Unsure' | 'Unlikely'

        Confidence rules:
        - 'Certain': direct statements without hedging
        - 'Likely': 'I think', 'probably', 'I believe'
        - 'Unsure': 'maybe', 'not sure', 'might'
        - 'Unlikely': 'I doubt', 'probably not'

        IMPORTANT: Even short answers like 'Tokyo', 'October', 'yes', 'public transport' carry information.
        If user provides an answer to a previous question — extract it as Assert event.
        Look at recent conversation context to understand what the answer refers to.
        Examples:
        - System asked 'when?' user says 'October' → Assert proposition_id='trip_month' content='Trip in October'
        - System asked 'where?' user says 'Tokyo, Kyoto' → Assert proposition_id='destinations' content='Cities: Tokyo and Kyoto'

        EXTRACT STRUCTURED PREDICATES — predicate MUST be a FIELD INSIDE the event object, NOT a separate element.

        CORRECT format (predicate inside event):
        [{ "type": "Assert", "propositionId": "user_lives_in_kyiv", "propositionContent": "User lives in Kyiv", "confidence": "Certain", "predicate": { "name": "LivesIn", "arguments": ["user", "Kyiv"] }, "isNegated": false }]

        WRONG format (DO NOT do this — predicate as separate array element):
        [{ "type": "Assert", "propositionId": "user_lives_in_kyiv", "propositionContent": "User lives in Kyiv", "confidence": "Certain" }, { "predicate": { "name": "LivesIn", "arguments": ["user", "Kyiv"] }, "isNegated": false }]

        Pattern examples (use "user" as the person argument):
        - 'My name is X' / 'I am X' → { "name": "HasName", "arguments": ["user", "X"] }
        - 'I live in X' / 'I'm from X' / 'I'm based in X' → { "name": "LivesIn", "arguments": ["user", "X"] }
        - 'I work as X' / 'I'm a X' → { "name": "WorksAs", "arguments": ["user", "X"] }
        - 'My budget is X' → { "name": "HasBudget", "arguments": ["user", "X"] }
        - 'I want to travel to X' / 'going to X' → { "name": "TravelsToOn", "arguments": ["user", "X", "unspecified"] }
        - 'I want to go to X in Y' → { "name": "TravelsToOn", "arguments": ["user", "X", "Y"] }
        - 'I prefer X accommodation' / 'I'd like X hotel' → { "name": "PrefersAccommodation", "arguments": ["user", "X"] }
        - 'I'm interested in X' / 'I like X' → { "name": "HasInterestIn", "arguments": ["user", "X"] }
        - 'I'm traveling with X' / 'X is coming with me' → { "name": "HasCompanion", "arguments": ["user", "X"] }
        - 'I'm available on X' / 'X works for me' → { "name": "IsAvailableOn", "arguments": ["user", "X"] }

        ALWAYS include "predicate" inside the event object if a pattern matches. Skip only if truly no pattern applies.
        For NEGATIONS ('I don't live in X', 'I'm not from X', 'I'm not a X'):
          - Include the predicate inside the event same way
          - Set "isNegated": true

        If no predicate pattern matches, omit the "predicate" field entirely.

        CONDITIONAL BELIEFS:
        If user says something like 'if X then Y', 'when X, Y is likely', 'X means Y', 'given X, then Y'
        — extract as a ConditionalBelief event with these fields:
        {
          "type": "ConditionalBelief",
          "propositionId": "<beliefId>",
          "propositionContent": "<belief description>",
          "confidence": "Likely",
          "conditionId": "<conditionId>",
          "conditionContent": "<condition description>"
        }

        Current known propositions: {contextFacts}
        Active goal proposition IDs (prefer using these as propositionId when relevant): {activeGoalIds}
        Return ONLY valid JSON array, no markdown, no explanation.
        """;

    public async Task<List<IEvent>> ParseAsync(
        string userMessage,
        EpistemicState state,
        ParticipantId userParticipant,
        ParticipantId systemParticipant,
        IReadOnlyList<string>? activeGoalIds = null)
    {
        var contextFacts = BuildContext(state, systemParticipant);
        var goalsHint = activeGoalIds is { Count: > 0 }
            ? string.Join(", ", activeGoalIds)
            : "none";
        var systemPrompt = SystemPromptTemplate
            .Replace("{contextFacts}", contextFacts)
            .Replace("{activeGoalIds}", goalsHint);

        tracer.LogEvent("EventParser", $"Calling LLM to parse: '{userMessage}'");

        string raw;
        try
        {
            raw = await client.CompleteAsync(systemPrompt, userMessage);
        }
        catch (Exception ex)
        {
            tracer.LogEvent("EventParser", $"LLM call failed: {ex.Message}");
            return [];
        }

        tracer.LogEvent("EventParser", $"LLM raw response: {raw}");

        List<ParsedEvent> parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<List<ParsedEvent>>(raw, JsonOptions) ?? [];
        }
        catch (JsonException ex)
        {
            tracer.LogEvent("EventParser", $"JSON parse failed: {ex.Message} — returning empty list");
            return [];
        }

        // Merge orphan predicate objects: LLM sometimes emits predicate as a separate array element
        for (var i = parsed.Count - 1; i >= 0; i--)
        {
            var item = parsed[i];
            if (string.IsNullOrEmpty(item.Type) && item.Predicate is not null && i > 0)
            {
                var prev = parsed[i - 1];
                tracer.LogEvent("EventParser",
                    $"Merging orphan predicate '{item.Predicate.Name}' into event '{prev.PropositionId}'");
                parsed[i - 1] = prev with { Predicate = item.Predicate, IsNegated = item.IsNegated };
                parsed.RemoveAt(i);
            }
        }
        parsed = parsed.Where(p => !string.IsNullOrEmpty(p.Type)).ToList();

        var events = new List<IEvent>(parsed.Count);
        foreach (var item in parsed)
        {
            var ev = ToEvent(item, userParticipant, systemParticipant, state);
            if (ev is not null)
            {
                var predInfo = item.Predicate is not null ? $" predicate={item.Predicate.Name}" : "";
                tracer.LogEvent("EventParser", $"Parsed event: {ev.GetType().Name} for '{item.PropositionId}'{predInfo}");
                events.Add(ev);
            }
        }

        return events;
    }

    private static string BuildContext(EpistemicState state, ParticipantId systemParticipant)
    {
        if (!state.HasParticipant(systemParticipant))
            return "none";

        var facts = state.GetParticipant(systemParticipant)
            .GetFacts(EpistemicLayer.SystemKnowledge)
            .TakeLast(5)
            .Select(f => $"{f.Proposition.Id}: {f.Proposition.Content}");

        var context = string.Join(", ", facts);
        return string.IsNullOrEmpty(context) ? "none" : context;
    }

    private IEvent? ToEvent(ParsedEvent item, ParticipantId user, ParticipantId system, EpistemicState state)
    {
        var prop = new Proposition(item.PropositionId, item.PropositionContent);
        var confidence = ParseConfidence(item.Confidence);
        var now = DateTime.UtcNow;
        var eventId = Guid.NewGuid();

        var structuredPredicate = BuildPredicate(item.Predicate);
        var isNegated = item.IsNegated;

        if (structuredPredicate is not null)
            tracer.LogEvent("EventParser",
                $"Structured predicate extracted: {structuredPredicate}{(isNegated ? " [NEGATED]" : "")}");

        return item.Type switch
        {
            "Assert" => new PublicAnnouncementEvent(
                eventId, now, user,
                new Fact(prop, FactSource.User, now, confidence, FactStatus.Belief, [],
                    null, structuredPredicate, isNegated),
                [system]),

            "Confirm" => new UserConfirmationEvent(eventId, now, user, prop, Confirmed: true),

            "Deny" => new UserConfirmationEvent(eventId, now, user, prop, Confirmed: false),

            "Question" => CreateQuestion(item, prop, confidence, user, system, state, eventId, now,
                structuredPredicate, isNegated),

            "ConditionalBelief" => CreateConditionalBelief(item, prop, confidence, user, system,
                eventId, now, structuredPredicate, isNegated),

            _ => null
        };
    }

    private IEvent CreateQuestion(
        ParsedEvent item, Proposition prop, ConfidenceLevel confidence,
        ParticipantId user, ParticipantId system,
        EpistemicState state, Guid eventId, DateTime now,
        Predicate? structuredPredicate, bool isNegated)
    {
        tracer.LogEvent("EventParser", $"User asked about: question_{item.PropositionId}");

        if (state.HasParticipant(system))
        {
            var existingFact = state.GetParticipant(system)
                .GetAllFacts()
                .FirstOrDefault(f => f.Proposition.Id == item.PropositionId ||
                    f.Proposition.Id.Contains(item.PropositionId));

            if (existingFact is not null)
            {
                tracer.LogEvent("EventParser",
                    $"Existing fact found for '{item.PropositionId}' — creating UncertaintyExpressionEvent");
                return new UncertaintyExpressionEvent(eventId, now, user, prop, confidence);
            }
        }

        return new PrivateLearningEvent(
            eventId, now, user,
            new Fact(prop, FactSource.Inferred, now, confidence, FactStatus.Belief, [],
                null, structuredPredicate, isNegated),
            Recipient: system);
    }

    private IEvent? CreateConditionalBelief(
        ParsedEvent item, Proposition beliefProp, ConfidenceLevel confidence,
        ParticipantId user, ParticipantId system,
        Guid eventId, DateTime now,
        Predicate? structuredPredicate, bool isNegated)
    {
        if (string.IsNullOrWhiteSpace(item.ConditionId))
        {
            tracer.LogEvent("EventParser", $"ConditionalBelief missing conditionId for '{item.PropositionId}' — skipping");
            return null;
        }

        var conditionalFact = new Fact(
            beliefProp, FactSource.User, now, confidence, FactStatus.Belief, [],
            null, structuredPredicate, isNegated,
            ConditionPropositionId: item.ConditionId);

        tracer.LogEvent("EventParser",
            $"ConditionalBelief: '{beliefProp.Id}' given condition '{item.ConditionId}'");

        return new ConditionalBeliefAssertedEvent(eventId, now, user, conditionalFact, system);
    }

    private Predicate? BuildPredicate(ParsedPredicateDto? dto)
    {
        if (dto is null || string.IsNullOrWhiteSpace(dto.Name) || dto.Arguments is null)
            return null;

        // Validate against ontology if available
        if (predicateOntology is not null)
        {
            var meta = predicateOntology.GetMetadata(dto.Name);
            if (meta is not null && dto.Arguments.Count != meta.Arity)
            {
                tracer.LogEvent("EventParser",
                    $"Predicate arity mismatch: {dto.Name}/{dto.Arguments.Count} expected /{meta.Arity} — skipping");
                return null;
            }
        }

        return new Predicate(dto.Name, dto.Arguments);
    }

    private static ConfidenceLevel ParseConfidence(string value) => value switch
    {
        "Certain"  => ConfidenceLevel.Certain,
        "Likely"   => ConfidenceLevel.Likely,
        "Unsure"   => ConfidenceLevel.Unsure,
        "Unlikely" => ConfidenceLevel.Unlikely,
        _          => ConfidenceLevel.Certain
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed record ParsedPredicateDto(
        string? Name,
        [property: JsonPropertyName("arguments")] List<string>? Arguments);

    private sealed record ParsedEvent(
        string Type = "",
        string PropositionId = "",
        string PropositionContent = "",
        string Confidence = "Certain",
        ParsedPredicateDto? Predicate = null,
        bool IsNegated = false,
        string? ConditionId = null,
        string? ConditionContent = null);
}
