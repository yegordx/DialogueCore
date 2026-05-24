using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public sealed class FormalContradictionDetector(
    IPredicateOntology predicateOntology,
    IExplainabilityTracer tracer) : IContradictionDetector
{
    public Task<ContradictionResult?> DetectAsync(
        EpistemicState state,
        ParticipantId participant,
        Fact incomingFact)
    {
        if (!state.HasParticipant(participant))
            return Task.FromResult<ContradictionResult?>(null);

        var existing = state.GetParticipant(participant).GetFacts(EpistemicLayer.SystemKnowledge);

        foreach (var existingFact in existing)
        {
            var conflict = CheckFormalConflict(existingFact, incomingFact);
            if (conflict is not null)
            {
                tracer.LogEvent("FormalContradiction",
                    $"{conflict} between '{existingFact.Proposition.Id}' and '{incomingFact.Proposition.Id}'");

                return Task.FromResult<ContradictionResult?>(new ContradictionResult(
                    existingFact, incomingFact, 1.0f,
                    $"Formal: {conflict}"));
            }
        }

        if (incomingFact.StructuredPredicate is null)
            tracer.LogEvent("FormalContradiction",
                $"Skipped ({incomingFact.Proposition.Id}, *): no structured predicates — formal-first policy");

        return Task.FromResult<ContradictionResult?>(null);
    }

    private string? CheckFormalConflict(Fact existing, Fact incoming)
    {
        if (existing.StructuredPredicate is not null && incoming.StructuredPredicate is not null)
        {
            // Case 1: Direct negation — P(args) vs ¬P(args)
            if (PredicatesEqual(existing.StructuredPredicate, incoming.StructuredPredicate) &&
                existing.IsNegated != incoming.IsNegated)
            {
                return $"Direct negation: {existing.StructuredPredicate}[neg={existing.IsNegated}] vs {incoming.StructuredPredicate}[neg={incoming.IsNegated}]";
            }

            // Case 2: Functional predicate conflict — P(x,y) vs P(x,z) where P is functional
            if (existing.StructuredPredicate.Name == incoming.StructuredPredicate.Name &&
                !existing.IsNegated && !incoming.IsNegated)
            {
                var meta = predicateOntology.GetMetadata(existing.StructuredPredicate.Name);
                if (meta is { IsFunctional: true })
                {
                    var argCount = existing.StructuredPredicate.Arguments.Count;
                    if (argCount == incoming.StructuredPredicate.Arguments.Count && argCount > 1)
                    {
                        var keyArgsMatch = true;
                        for (var i = 0; i < argCount - 1; i++)
                        {
                            if (!existing.StructuredPredicate.Arguments[i].Equals(
                                    incoming.StructuredPredicate.Arguments[i],
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                keyArgsMatch = false;
                                break;
                            }
                        }

                        var valuesDiffer = !existing.StructuredPredicate.Arguments[^1].Equals(
                            incoming.StructuredPredicate.Arguments[^1],
                            StringComparison.OrdinalIgnoreCase);

                        if (keyArgsMatch && valuesDiffer)
                            return $"Functional conflict on {existing.StructuredPredicate.Name}: {existing.StructuredPredicate} vs {incoming.StructuredPredicate}";
                    }
                }
            }
        }

        // Case 3: Text-based negation (fallback for facts without StructuredPredicate)
        var existingContent = existing.Proposition.Content.Trim();
        var incomingContent = incoming.Proposition.Content.Trim();

        if (existingContent.StartsWith('¬') &&
            existingContent[1..].Equals(incomingContent, StringComparison.OrdinalIgnoreCase))
            return "Text negation: ¬φ vs φ";

        if (incomingContent.StartsWith('¬') &&
            incomingContent[1..].Equals(existingContent, StringComparison.OrdinalIgnoreCase))
            return "Text negation: φ vs ¬φ";

        return null;
    }

    private static bool PredicatesEqual(Predicate a, Predicate b)
    {
        if (a.Name != b.Name || a.Arguments.Count != b.Arguments.Count) return false;
        for (var i = 0; i < a.Arguments.Count; i++)
            if (!a.Arguments[i].Equals(b.Arguments[i], StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }


}
