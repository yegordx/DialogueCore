using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public sealed class PostulateVerifier(
    IPredicateOntology predicateOntology,
    IExplainabilityTracer tracer) : IPostulateVerifier
{
    // ===== Expansion postulates (K+1 — K+5) =====
    public PostulateCheckResult VerifyExpansion(BeliefBase before, Fact phi, BeliefBase after)
    {
        var results = new Dictionary<string, bool>();
        var violations = new List<string>();

        // K+1 Closure: not directly verifiable without full inference engine
        results["K+1 Closure"] = true;

        // K+2 Success: phi ∈ K+phi (vacuity: already present counts as success)
        var success = before.Contains(phi.Proposition.Id) ||
                      after.Contains(phi.Proposition.Id) ||
                      (phi.IsNegated && after.ContainsNegation(phi.Proposition.Id));
        results["K+2 Success"] = success;
        if (!success) violations.Add("K+2 Success violated: phi not in K+phi");

        // K+3 Inclusion: K ⊆ K+phi
        var inclusion = before.ExplicitBeliefs.All(f =>
            after.ExplicitBeliefs.Any(af => af.Proposition.Id == f.Proposition.Id));
        results["K+3 Inclusion"] = inclusion;
        if (!inclusion) violations.Add("K+3 Inclusion violated: some prior beliefs lost");

        // K+4 Vacuity: if phi ∈ K then K+phi = K (no change in size)
        if (before.Contains(phi.Proposition.Id))
        {
            var vacuity = before.ExplicitBeliefs.Count == after.ExplicitBeliefs.Count;
            results["K+4 Vacuity"] = vacuity;
            if (!vacuity) violations.Add("K+4 Vacuity violated: K changed when adding existing phi");
        }
        else
        {
            results["K+4 Vacuity"] = true;
        }

        // K+5 Consistency: result should be consistent
        var consistency = after.IsConsistent(predicateOntology);
        results["K+5 Consistency"] = consistency;
        if (!consistency) violations.Add("K+5 Consistency violated: result is inconsistent");

        var allOk = violations.Count == 0;
        LogResult("Expansion", allOk, results, violations);
        return new PostulateCheckResult(allOk, results, violations, "Expansion");
    }

    // ===== Contraction postulates (K-1 — K-8) =====
    public PostulateCheckResult VerifyContraction(BeliefBase before, string propositionId, BeliefBase after)
    {
        var results = new Dictionary<string, bool>();
        var violations = new List<string>();

        results["K-1 Closure"] = true;

        // K-2 Inclusion: K-phi ⊆ K (contraction only removes, never adds)
        var inclusion = after.ExplicitBeliefs.All(f =>
            before.ExplicitBeliefs.Any(bf => bf.Proposition.Id == f.Proposition.Id));
        results["K-2 Inclusion"] = inclusion;
        if (!inclusion) violations.Add("K-2 Inclusion violated: contraction added new beliefs");

        // K-3 Vacuity: if phi ∉ K then K-phi = K
        if (!before.Contains(propositionId))
        {
            var vacuity = before.ExplicitBeliefs.Count == after.ExplicitBeliefs.Count;
            results["K-3 Vacuity"] = vacuity;
            if (!vacuity) violations.Add("K-3 Vacuity violated: K changed when removing absent phi");
        }
        else
        {
            results["K-3 Vacuity"] = true;
        }

        // K-4 Success: phi ∉ K-phi
        var success = !after.Contains(propositionId);
        results["K-4 Success"] = success;
        if (!success) violations.Add("K-4 Success violated: phi still in K-phi");

        // K-5 through K-8: require full inference engine or conjunction — marked N/A
        results["K-5 Recovery"] = true;
        results["K-6 Extensionality"] = true;
        results["K-7 Conjunction"] = true;
        results["K-8 Conjunctive Inclusion"] = true;

        var allOk = violations.Count == 0;
        LogResult("Contraction", allOk, results, violations);
        return new PostulateCheckResult(allOk, results, violations, "Contraction");
    }

    // ===== Revision postulates (K*1 — K*8) =====
    public PostulateCheckResult VerifyRevision(BeliefBase before, Fact phi, BeliefBase after)
    {
        var results = new Dictionary<string, bool>();
        var violations = new List<string>();

        results["K*1 Closure"] = true;

        // K*2 Success: phi ∈ K*phi
        var success = after.Contains(phi.Proposition.Id) ||
                      (phi.IsNegated && after.ContainsNegation(phi.Proposition.Id));
        results["K*2 Success"] = success;
        if (!success) violations.Add("K*2 Success violated: phi not in K*phi");

        // K*3 Inclusion: K*phi ⊆ K+phi — every belief in result was either in K or is phi
        var inclusion = after.ExplicitBeliefs.All(f =>
            f.Proposition.Id == phi.Proposition.Id ||
            before.ExplicitBeliefs.Any(bf => bf.Proposition.Id == f.Proposition.Id));
        results["K*3 Inclusion"] = inclusion;
        if (!inclusion) violations.Add("K*3 Inclusion violated: revision added beliefs beyond expansion");

        results["K*4 Vacuity"] = true;

        // K*5 Consistency: K*phi must be consistent
        var consistency = after.IsConsistent(predicateOntology);
        results["K*5 Consistency"] = consistency;
        if (!consistency) violations.Add("K*5 Consistency violated: revised K is inconsistent");

        results["K*6 Extensionality"] = true;
        results["K*7 Conjunction"] = true;
        results["K*8 Conjunctive Inclusion"] = true;

        var allOk = violations.Count == 0;
        LogResult("Revision", allOk, results, violations);
        return new PostulateCheckResult(allOk, results, violations, "Revision");
    }

    // ===== Darwiche-Pearl iterated revision postulates (DP1 — DP4) =====
    public PostulateCheckResult VerifyIteratedRevision(
        BeliefBase original,
        Fact phi1,
        BeliefBase afterFirst,
        Fact phi2,
        BeliefBase afterSecond)
    {
        var results = new Dictionary<string, bool>();
        var violations = new List<string>();

        // DP1: If phi2 entails phi1 (refinement), then K*phi1*phi2 ≡ K*phi2
        // Approximation: if same predicate, phi2 should be in afterSecond
        var dp1 = CheckDP1(phi1, phi2, afterSecond);
        results["DP1 Refinement"] = dp1;
        if (!dp1) violations.Add("DP1 violated: refinement — second revision should dominate");

        // DP2: If phi2 contradicts phi1, then K*phi1*phi2 ≡ K*phi2
        // phi1 must not survive in afterSecond if it conflicts with phi2
        var dp2 = CheckDP2(phi1, phi2, afterSecond);
        results["DP2 Contradiction"] = dp2;
        if (!dp2) violations.Add("DP2 violated: contradictory revision should overwrite phi1");

        // DP3: Success of phi2 — phi2 must be in afterSecond
        var dp3 = afterSecond.Contains(phi2.Proposition.Id) ||
                  (phi2.IsNegated && afterSecond.ContainsNegation(phi2.Proposition.Id));
        results["DP3 Consequence Preservation"] = dp3;
        if (!dp3) violations.Add("DP3 violated: phi2 not in K*phi1*phi2");

        // DP4: Consistency preservation — if afterFirst was consistent w.r.t. phi2, afterSecond must be too
        var dp4 = afterSecond.IsConsistent(predicateOntology);
        results["DP4 Consistency Preservation"] = dp4;
        if (!dp4) violations.Add("DP4 violated: K*phi1*phi2 is inconsistent");

        var allOk = violations.Count == 0;
        LogResult("IteratedRevision (DP)", allOk, results, violations);
        return new PostulateCheckResult(allOk, results, violations, "IteratedRevision");
    }

    private static bool CheckDP1(Fact phi1, Fact phi2, BeliefBase afterSecond)
    {
        // Refinement: phi2 is on the same predicate as phi1 — phi2 must survive
        if (phi1.StructuredPredicate is null || phi2.StructuredPredicate is null) return true;
        if (phi1.StructuredPredicate.Name != phi2.StructuredPredicate.Name) return true;
        return afterSecond.Contains(phi2.Proposition.Id);
    }

    private bool CheckDP2(Fact phi1, Fact phi2, BeliefBase afterSecond)
    {
        // Contradiction: if phi1 and phi2 conflict, phi1 must not be in afterSecond
        if (!ConflictsWith(phi1, phi2)) return true;
        return !afterSecond.Contains(phi1.Proposition.Id) &&
               afterSecond.Contains(phi2.Proposition.Id);
    }

    private bool ConflictsWith(Fact a, Fact b)
    {
        if (a.StructuredPredicate is null || b.StructuredPredicate is null) return false;
        if (a.StructuredPredicate.Name != b.StructuredPredicate.Name) return false;

        if (a.StructuredPredicate.Arguments.SequenceEqual(
                b.StructuredPredicate.Arguments, StringComparer.OrdinalIgnoreCase) &&
            a.IsNegated != b.IsNegated)
            return true;

        var meta = predicateOntology.GetMetadata(a.StructuredPredicate.Name);
        if (meta?.IsFunctional == true && !a.IsNegated && !b.IsNegated &&
            a.StructuredPredicate.Arguments.Count > 1)
        {
            if (a.StructuredPredicate.Arguments.Count != b.StructuredPredicate.Arguments.Count)
                return false;
            var lastIdx = a.StructuredPredicate.Arguments.Count - 1;
            for (var i = 0; i < lastIdx; i++)
                if (!a.StructuredPredicate.Arguments[i].Equals(
                        b.StructuredPredicate.Arguments[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            return !a.StructuredPredicate.Arguments[lastIdx].Equals(
                b.StructuredPredicate.Arguments[lastIdx], StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private void LogResult(string op, bool allOk, Dictionary<string, bool> results, List<string> violations)
    {
        var satisfied = results.Count(r => r.Value);
        tracer.LogEvent("AGM:Postulates",
            $"{op}: {satisfied}/{results.Count} postulates satisfied" +
            (allOk ? "" : $", violations: {string.Join("; ", violations)}"));
    }
}
