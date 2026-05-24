using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public sealed class BeliefBase
{
    private readonly HashSet<Fact> _explicitBeliefs;
    private readonly IModelChecker _modelChecker;

    public ParticipantId Agent { get; }
    public IReadOnlySet<Fact> ExplicitBeliefs => _explicitBeliefs;

    public BeliefBase(ParticipantId agent, IEnumerable<Fact> beliefs, IModelChecker modelChecker)
    {
        Agent = agent;
        _explicitBeliefs = beliefs.ToHashSet();
        _modelChecker = modelChecker;
    }

    // Membership: φ ∈ Cn(K) — logical entailment
    public bool Entails(EpistemicFormula formula, EpistemicState state) =>
        _modelChecker.Check(state, formula);

    public bool Contains(string propositionId) =>
        _explicitBeliefs.Any(f => f.Proposition.Id == propositionId && !f.IsNegated);

    public bool ContainsNegation(string propositionId) =>
        _explicitBeliefs.Any(f => f.Proposition.Id == propositionId && f.IsNegated);

    // Consistency check: ¬∃φ such that K ⊨ φ ∧ K ⊨ ¬φ
    public bool IsConsistent(IPredicateOntology ontology)
    {
        foreach (var fact in _explicitBeliefs)
        {
            if (fact.StructuredPredicate is null) continue;
            foreach (var other in _explicitBeliefs)
            {
                if (ReferenceEquals(fact, other)) continue;
                if (HasConflict(fact, other, ontology)) return false;
            }
        }
        return true;
    }

    private static bool HasConflict(Fact a, Fact b, IPredicateOntology ontology)
    {
        if (a.StructuredPredicate is null || b.StructuredPredicate is null) return false;

        // Direct negation
        if (a.StructuredPredicate.Name == b.StructuredPredicate.Name &&
            a.StructuredPredicate.Arguments.SequenceEqual(b.StructuredPredicate.Arguments,
                StringComparer.OrdinalIgnoreCase) &&
            a.IsNegated != b.IsNegated)
            return true;

        // Functional conflict
        if (a.StructuredPredicate.Name == b.StructuredPredicate.Name &&
            !a.IsNegated && !b.IsNegated)
        {
            var meta = ontology.GetMetadata(a.StructuredPredicate.Name);
            if (meta?.IsFunctional == true && a.StructuredPredicate.Arguments.Count > 1)
            {
                var lastIdx = a.StructuredPredicate.Arguments.Count - 1;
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

    public BeliefBase WithAdded(Fact fact)
    {
        var newSet = new HashSet<Fact>(_explicitBeliefs) { fact };
        return new BeliefBase(Agent, newSet, _modelChecker);
    }

    public BeliefBase WithRemoved(Fact fact)
    {
        var newSet = new HashSet<Fact>(_explicitBeliefs);
        newSet.Remove(fact);
        return new BeliefBase(Agent, newSet, _modelChecker);
    }

    public BeliefBase WithRemovedById(string propositionId)
    {
        var newSet = _explicitBeliefs
            .Where(f => f.Proposition.Id != propositionId)
            .ToHashSet();
        return new BeliefBase(Agent, newSet, _modelChecker);
    }
}
