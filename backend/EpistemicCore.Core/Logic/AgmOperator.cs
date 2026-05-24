using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public sealed class AgmOperator(
    ISelectionFunction selectionFunction,
    IPredicateOntology predicateOntology,
    IExplainabilityTracer tracer) : IAgmOperator
{
    private readonly List<RevisionHistoryEntry> _history = new();

    public IReadOnlyList<RevisionHistoryEntry> History => _history;

    // Expansion K+φ — add phi, no consistency check required
    public AgmResult Expand(BeliefBase k, Fact phi)
    {
        tracer.LogEvent("AGM:Expand", $"K + {phi.Proposition.Id} for agent {k.Agent}");

        // K+4 Vacuity: if phi already in K, return K unchanged
        if (k.Contains(phi.Proposition.Id) && !phi.IsNegated)
        {
            tracer.LogEvent("AGM:Expand", $"Vacuity (K+4): {phi.Proposition.Id} already in K, no change");
            return new AgmResult(k, "Expand", "Vacuity — already known", [], []);
        }

        var result = k.WithAdded(phi);
        tracer.LogEvent("AGM:Expand", $"Added {phi.Proposition.Id} to K");
        return new AgmResult(result, "Expand", $"Added {phi.Proposition.Id}", [phi], []);
    }

    // Contraction K-φ — remove phi and any fact with that id
    public AgmResult Contract(BeliefBase k, string propositionId)
    {
        tracer.LogEvent("AGM:Contract", $"K - {propositionId} for agent {k.Agent}");

        // K-3 Vacuity: if phi not in K, return K unchanged
        if (!k.Contains(propositionId))
        {
            tracer.LogEvent("AGM:Contract", $"Vacuity (K-3): {propositionId} not in K, no change");
            return new AgmResult(k, "Contract", "Vacuity — not in K", [], []);
        }

        var removed = k.ExplicitBeliefs.Where(f => f.Proposition.Id == propositionId).ToList();
        var result = k.WithRemovedById(propositionId);
        tracer.LogEvent("AGM:Contract", $"Removed {removed.Count} facts with id {propositionId}");
        return new AgmResult(result, "Contract", $"Removed {propositionId}", [], removed);
    }

    // Revision K*φ — Levi identity: K*φ = (K - ¬φ) + φ
    public AgmResult Revise(BeliefBase k, Fact phi)
    {
        var result = ReviseCore(k, phi);
        _history.Add(new RevisionHistoryEntry(DateTime.UtcNow, phi, result));
        return result;
    }

    private AgmResult ReviseCore(BeliefBase k, Fact phi)
    {
        tracer.LogEvent("AGM:Revise",
            $"K * {phi.Proposition.Id} for agent {k.Agent} (K has {k.ExplicitBeliefs.Count} facts)");

        var conflicts = FindConflicts(k, phi);
        tracer.LogEvent("AGM:Revise",
            $"Found {conflicts.Count} conflicting facts in K for '{phi.Proposition.Id}'");

        foreach (var c in conflicts)
            tracer.LogEvent("AGM:Revise",
                $"  Conflict: {c.Proposition.Id} ({c.StructuredPredicate?.ToString() ?? "no predicate"})");

        // K*4 Vacuity: no conflicts → reduce to expansion
        if (conflicts.Count == 0)
        {
            tracer.LogEvent("AGM:Revise", "Vacuity (K*4): no conflicts, reducing to expansion");
            return Expand(k, phi);
        }

        // Resolve each conflict via selection function
        var currentK = k;
        var allRemoved = new List<Fact>();

        foreach (var conflict in conflicts)
        {
            var winner = selectionFunction.Select(conflict, phi);
            if (!ReferenceEquals(winner, phi))
            {
                tracer.LogEvent("AGM:Revise",
                    $"Conflict resolved in favor of existing {conflict.Proposition.Id} — rejecting {phi.Proposition.Id}");
                return new AgmResult(k, "Revise", "Existing belief preferred", [], []);
            }

            // phi wins — contract conflicting fact (Levi step 1)
            currentK = currentK.WithRemoved(conflict);
            allRemoved.Add(conflict);
            tracer.LogEvent("AGM:Revise",
                $"Removed conflicting {conflict.Proposition.Id} via Levi identity step 1 (contraction)");
        }

        // Levi step 2 — expand with phi
        var finalK = currentK.WithAdded(phi);
        tracer.LogEvent("AGM:Revise",
            $"Added {phi.Proposition.Id} via Levi identity step 2 (expansion)");

        return new AgmResult(
            finalK, "Revise",
            $"Levi identity: removed {allRemoved.Count} conflicts, added {phi.Proposition.Id}",
            [phi], allRemoved);
    }

    // Multiple revision: K * (φ₁, …, φₙ) — simultaneous revision by a set of facts
    public AgmResult ReviseMultiple(BeliefBase k, IReadOnlyList<Fact> phis)
    {
        tracer.LogEvent("AGM:MultipleRevise",
            $"K * ({phis.Count} facts) for agent {k.Agent}");

        if (phis.Count == 0)
            return new AgmResult(k, "MultipleRevise", "Empty input — no change", [], []);

        if (phis.Count == 1)
            return Revise(k, phis[0]);

        // Check mutual consistency of inputs; resolve conflicts via selection function
        var consistent = new List<Fact>(phis);
        for (var i = 0; i < consistent.Count; i++)
        {
            for (var j = i + 1; j < consistent.Count; j++)
            {
                if (!HasConflict(consistent[i], consistent[j], predicateOntology)) continue;

                var winner = selectionFunction.Select(consistent[i], consistent[j]);
                var loser  = ReferenceEquals(winner, consistent[i]) ? consistent[j] : consistent[i];
                tracer.LogEvent("AGM:MultipleRevise",
                    $"Input conflict: '{consistent[i].Proposition.Id}' vs '{consistent[j].Proposition.Id}' — dropped '{loser.Proposition.Id}'");
                consistent.Remove(loser);
                // Restart scan after mutation
                i = -1;
                break;
            }
        }

        // Apply each consistent input sequentially via ReviseCore
        var current    = k;
        var allAdded   = new List<Fact>();
        var allRemoved = new List<Fact>();

        foreach (var phi in consistent)
        {
            var result = ReviseCore(current, phi);
            current = result.Result;
            allAdded.AddRange(result.AddedFacts);
            allRemoved.AddRange(result.RemovedFacts);
        }

        tracer.LogEvent("AGM:MultipleRevise",
            $"Multiple revision complete: added {allAdded.Count}, removed {allRemoved.Count}");

        _history.Add(new RevisionHistoryEntry(DateTime.UtcNow,
            consistent.First(), new AgmResult(current, "MultipleRevise",
                $"Multi-revision by {consistent.Count} facts", allAdded, allRemoved)));

        return new AgmResult(current, "MultipleRevise",
            $"Multi-revision by {consistent.Count} facts", allAdded, allRemoved);
    }

    private List<Fact> FindConflicts(BeliefBase k, Fact phi)
    {
        var conflicts = new List<Fact>();
        foreach (var existing in k.ExplicitBeliefs)
        {
            if (existing.Proposition.Id == phi.Proposition.Id) continue;
            if (HasConflict(existing, phi, predicateOntology))
                conflicts.Add(existing);
        }
        return conflicts;
    }

    private static bool HasConflict(Fact a, Fact b, IPredicateOntology ontology)
    {
        if (a.StructuredPredicate is null || b.StructuredPredicate is null) return false;

        if (a.StructuredPredicate.Name != b.StructuredPredicate.Name) return false;

        // Direct negation: P(args) vs ¬P(args)
        if (a.StructuredPredicate.Arguments.SequenceEqual(b.StructuredPredicate.Arguments,
                StringComparer.OrdinalIgnoreCase) &&
            a.IsNegated != b.IsNegated)
            return true;

        // Functional conflict: P(x,y) vs P(x,z) where P functional and y≠z
        if (!a.IsNegated && !b.IsNegated)
        {
            var meta = ontology.GetMetadata(a.StructuredPredicate.Name);
            if (meta?.IsFunctional == true && a.StructuredPredicate.Arguments.Count > 1)
            {
                var lastIdx = a.StructuredPredicate.Arguments.Count - 1;
                if (a.StructuredPredicate.Arguments.Count != b.StructuredPredicate.Arguments.Count)
                    return false;
                for (var i = 0; i < lastIdx; i++)
                    if (!a.StructuredPredicate.Arguments[i].Equals(
                            b.StructuredPredicate.Arguments[i],
                            StringComparison.OrdinalIgnoreCase))
                        return false;
                return !a.StructuredPredicate.Arguments[lastIdx].Equals(
                    b.StructuredPredicate.Arguments[lastIdx],
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }
}
