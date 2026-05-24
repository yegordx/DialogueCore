using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public sealed class PredicateExtractor(IPredicateOntology ontology)
{
    public bool AreContradictory(Fact a, Fact b)
    {
        if (a.StructuredPredicate is null || b.StructuredPredicate is null)
            return false;

        var pa = a.StructuredPredicate;
        var pb = b.StructuredPredicate;

        if (pa.Name != pb.Name || pa.Arguments.Count != pb.Arguments.Count)
            return false;

        // Direct negation: P(x,y) vs ¬P(x,y) — same predicate, one is negated
        if (pa.Equals(pb) && a.IsNegated != b.IsNegated)
            return true;

        // Functional conflict: P(x,y) vs P(x,z) where y≠z and P is functional
        // First argument(s) match (the "key"), last argument differs (the "value")
        if (!a.IsNegated && !b.IsNegated && ontology.IsFunctional(pa.Name))
        {
            // All arguments except the last must match (key columns)
            var keyCount = pa.Arguments.Count - 1;
            var keysMatch = Enumerable.Range(0, keyCount)
                .All(i => string.Equals(pa.Arguments[i], pb.Arguments[i], StringComparison.OrdinalIgnoreCase));

            var valuesConflict = !string.Equals(
                pa.Arguments[^1], pb.Arguments[^1], StringComparison.OrdinalIgnoreCase);

            if (keysMatch && valuesConflict)
                return true;
        }

        return false;
    }

    public bool MatchesGoal(Fact fact, Predicate goalPattern)
    {
        if (fact.StructuredPredicate is null)
            return false;

        var fp = fact.StructuredPredicate;
        if (fp.Name != goalPattern.Name || fp.Arguments.Count != goalPattern.Arguments.Count)
            return false;

        // Variables start with '?' — they match anything
        return goalPattern.Arguments
            .Zip(fp.Arguments, (pattern, actual) =>
                pattern.StartsWith('?') ||
                string.Equals(pattern, actual, StringComparison.OrdinalIgnoreCase))
            .All(matches => matches);
    }
}
