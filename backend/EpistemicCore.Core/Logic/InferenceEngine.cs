using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.Core.Logic;

public sealed class InferenceEngine(IModelChecker modelChecker, IExplainabilityTracer tracer) : IInferenceEngine
{
    public Task<InferenceResult> InferAsync(EpistemicState state, ParticipantId? agent = null)
    {
        var derivedFacts = new List<Fact>();
        var appliedRules = new List<AppliedRule>();

        var targets = agent is not null
            ? state.Participants.Keys.Where(a => a == agent).ToList()
            : state.Participants.Keys.ToList();

        foreach (var agentId in targets)
        {
            ApplyModusPonens(state, agentId, derivedFacts, appliedRules);
            ApplyModusTollens(state, agentId, derivedFacts, appliedRules);
            ApplyDisjunctiveSyllogism(state, agentId, derivedFacts, appliedRules);
            ApplyAxiomT(state, agentId, derivedFacts, appliedRules);
            ApplyAxiomD(state, agentId, derivedFacts, appliedRules);
            ApplyExistentialGeneralization(state, agentId, derivedFacts, appliedRules);
            ApplyUniversalInstantiation(state, agentId, derivedFacts, appliedRules);
            ApplyConditionalBeliefTrigger(state, agentId, derivedFacts, appliedRules);
            ApplyPositiveIntrospection(state, agentId, derivedFacts, appliedRules);
            ApplyNegativeIntrospection(state, agentId, derivedFacts, appliedRules);
        }

        ApplyKnowledgeSharingInGroup(state, derivedFacts, appliedRules);
        ApplyCommonKnowledgeInduction(state, derivedFacts, appliedRules);

        return Task.FromResult(new InferenceResult(derivedFacts, appliedRules));
    }

    // Rule 1: Modus Ponens — K_a(φ→ψ) ∧ K_a(φ) ⊢ K_a(ψ)
    private void ApplyModusPonens(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var facts = p.GetFacts(EpistemicLayer.SystemKnowledge).ToList();

        var implications = facts.Where(f => f.Proposition.Content.Contains(" → ")).ToList();

        foreach (var impl in implications)
        {
            var parts = impl.Proposition.Content.Split(" → ", 2);
            if (parts.Length != 2) continue;

            var antecedentContent = parts[0].Trim();
            var consequentContent = parts[1].Trim();

            var antecedentFact = facts.FirstOrDefault(f =>
                f.Proposition.Content.Equals(antecedentContent, StringComparison.OrdinalIgnoreCase));
            if (antecedentFact is null) continue;

            var alreadyKnown = facts.Any(f =>
                f.Proposition.Content.Equals(consequentContent, StringComparison.OrdinalIgnoreCase));
            if (alreadyKnown) continue;

            var minConfidence = (ConfidenceLevel)Math.Min((int)impl.Confidence, (int)antecedentFact.Confidence);
            var derivedProp = new Proposition($"mp_{agentId}_{DateTime.UtcNow.Ticks}", consequentContent);
            var derivedFact = new Fact(derivedProp, FactSource.Inferred, DateTime.UtcNow,
                minConfidence, FactStatus.Knowledge, [], impl.Proposition.Id);

            derived.Add(derivedFact);

            var fromFormula = $"K_{agentId}({impl.Proposition.Content}) ∧ K_{agentId}({antecedentContent})";
            var derivedFormula = $"K_{agentId}({consequentContent})";
            rules.Add(new AppliedRule("ModusPonens", fromFormula, derivedFormula, agentId));
            tracer.LogEvent("InferenceEngine", $"Applied ModusPonens for {agentId}: {fromFormula} ⊢ {derivedFormula}");
        }
    }

    // Rule 2: Modus Tollens — K_a(φ→ψ) ∧ K_a(¬ψ) ⊢ K_a(¬φ)
    private void ApplyModusTollens(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var facts = p.GetFacts(EpistemicLayer.SystemKnowledge).ToList();

        var implications = facts.Where(f => f.Proposition.Content.Contains(" → ")).ToList();
        var negatedFacts = facts.Where(f => f.IsNegated).ToList();

        foreach (var impl in implications)
        {
            var parts = impl.Proposition.Content.Split(" → ", 2);
            if (parts.Length != 2) continue;

            var antecedent = parts[0].Trim();
            var consequent = parts[1].Trim();

            var negConsequent = negatedFacts.FirstOrDefault(f =>
                f.Proposition.Content.Equals(consequent, StringComparison.OrdinalIgnoreCase));
            if (negConsequent is null) continue;

            var negAntId = $"mt_neg_{antecedent.Replace(" ", "_")}";
            if (facts.Any(f => f.Proposition.Id == negAntId)) continue;

            var minConfidence = (ConfidenceLevel)Math.Min((int)impl.Confidence, (int)negConsequent.Confidence);
            var derivedProp = new Proposition(negAntId, $"¬{antecedent}");
            var derivedFact = new Fact(derivedProp, FactSource.Inferred, DateTime.UtcNow,
                minConfidence, FactStatus.Knowledge, [], impl.Proposition.Id, null, IsNegated: true);
            derived.Add(derivedFact);

            var fromFormula = $"K_{agentId}({impl.Proposition.Content}) ∧ K_{agentId}(¬{consequent})";
            var derivedFormula = $"K_{agentId}(¬{antecedent})";
            rules.Add(new AppliedRule("ModusTollens", fromFormula, derivedFormula, agentId));
            tracer.LogEvent("InferenceEngine",
                $"Applied ModusTollens for {agentId}: {fromFormula} ⊢ {derivedFormula}");
        }
    }

    // Rule 3: Disjunctive Syllogism — K_a(φ∨ψ) ∧ K_a(¬φ) ⊢ K_a(ψ)
    private void ApplyDisjunctiveSyllogism(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var facts = p.GetFacts(EpistemicLayer.SystemKnowledge).ToList();

        var disjunctions = facts.Where(f => f.Proposition.Content.Contains(" ∨ ")).ToList();

        foreach (var disj in disjunctions)
        {
            var parts = disj.Proposition.Content.Split(" ∨ ", 2);
            if (parts.Length != 2) continue;

            var left  = parts[0].Trim();
            var right = parts[1].Trim();

            // ¬left → derive right
            var negLeft = facts.FirstOrDefault(f => f.IsNegated &&
                f.Proposition.Content.Equals(left, StringComparison.OrdinalIgnoreCase));
            if (negLeft is not null)
                DeriveDisjunct(facts, disj, negLeft, right, left, agentId, derived, rules);

            // ¬right → derive left
            var negRight = facts.FirstOrDefault(f => f.IsNegated &&
                f.Proposition.Content.Equals(right, StringComparison.OrdinalIgnoreCase));
            if (negRight is not null)
                DeriveDisjunct(facts, disj, negRight, left, right, agentId, derived, rules);
        }
    }

    private void DeriveDisjunct(List<Fact> facts, Fact disj, Fact negation,
        string conclusion, string eliminated, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var dsId = $"ds_{conclusion.Replace(" ", "_")}";
        if (facts.Any(f => f.Proposition.Id == dsId)) return;

        var minConfidence = (ConfidenceLevel)Math.Min((int)disj.Confidence, (int)negation.Confidence);
        var derivedProp = new Proposition(dsId, conclusion);
        var derivedFact = new Fact(derivedProp, FactSource.Inferred, DateTime.UtcNow,
            minConfidence, FactStatus.Knowledge, [], disj.Proposition.Id);
        derived.Add(derivedFact);

        var fromFormula  = $"K_{agentId}({disj.Proposition.Content}) ∧ K_{agentId}(¬{eliminated})";
        var derivedFormula = $"K_{agentId}({conclusion})";
        rules.Add(new AppliedRule("DisjunctiveSyllogism", fromFormula, derivedFormula, agentId));
        tracer.LogEvent("InferenceEngine",
            $"Applied DisjunctiveSyllogism for {agentId}: {fromFormula} ⊢ {derivedFormula}");
    }

    // Axiom T (factivity): K_a(φ) → φ
    // If external tool evidence (Certain) contradicts a known fact, flag the inconsistency
    private void ApplyAxiomT(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var knownFacts = p.GetFacts(EpistemicLayer.SystemKnowledge)
            .Where(f => !IsMetaFact(f))
            .ToList();

        foreach (var fact in knownFacts)
        {
            foreach (var otherAgent in state.Participants.Keys.Where(a => a != agentId))
            {
                var externalEvidence = state.GetParticipant(otherAgent)
                    .GetFacts(EpistemicLayer.SystemKnowledge)
                    .Where(f => f.Source == FactSource.Tool && f.Confidence == ConfidenceLevel.Certain);

                foreach (var external in externalEvidence)
                {
                    if (!DirectlyContradicts(fact, external)) continue;

                    var fromFormula    = $"K_{agentId}({fact.Proposition.Id}) but external evidence contradicts";
                    var derivedFormula = $"B_{agentId}({fact.Proposition.Id}) [downgraded by Axiom T]";
                    rules.Add(new AppliedRule("AxiomT", fromFormula, derivedFormula, agentId));
                    tracer.LogEvent("InferenceEngine",
                        $"Applied AxiomT for {agentId}: K → B downgrade due to factivity violation");
                }
            }
        }
    }

    // Axiom D (consistency of belief): B_a(φ) ∧ B_a(¬φ) → ⊥
    private void ApplyAxiomD(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var beliefs = p.GetFacts(EpistemicLayer.SystemBelief).ToList();

        foreach (var belief in beliefs)
        {
            if (belief.StructuredPredicate is null) continue;

            var negation = beliefs.FirstOrDefault(b =>
                b.StructuredPredicate is not null &&
                b.StructuredPredicate.Name == belief.StructuredPredicate.Name &&
                b.StructuredPredicate.Arguments.SequenceEqual(belief.StructuredPredicate.Arguments) &&
                b.IsNegated != belief.IsNegated);

            if (negation is null) continue;

            var fromFormula    = $"B_{agentId}({belief.Proposition.Id}) ∧ B_{agentId}(¬{belief.Proposition.Id})";
            var derivedFormula = "⊥ [Axiom D violated — inconsistent beliefs]";
            rules.Add(new AppliedRule("AxiomD", fromFormula, derivedFormula, agentId));
            tracer.LogEvent("InferenceEngine",
                $"Applied AxiomD for {agentId}: detected belief inconsistency on '{belief.Proposition.Id}'");
        }
    }

    // Rule 4: Positive Introspection (axiom 4) — K_a(φ) ⊢ K_a(K_a(φ))
    private void ApplyPositiveIntrospection(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var knownFacts = p.GetFacts(EpistemicLayer.SystemKnowledge)
            .Where(f => !IsMetaFact(f))
            .ToList();
        var alreadyInHigherOrder = p.GetFacts(EpistemicLayer.SystemBelievesUserKnows)
            .Select(f => f.Proposition.Id)
            .ToHashSet();

        foreach (var fact in knownFacts)
        {
            if (alreadyInHigherOrder.Contains(fact.Proposition.Id)) continue;

            var higherOrderFact = fact with
            {
                Timestamp = DateTime.UtcNow,
                InferredFromId = fact.Proposition.Id
            };
            derived.Add(higherOrderFact);

            var fromFormula    = $"K_{agentId}({fact.Proposition.Id})";
            var derivedFormula = $"K_{agentId}(K_{agentId}({fact.Proposition.Id}))";
            rules.Add(new AppliedRule("PositiveIntrospection", fromFormula, derivedFormula, agentId));
            tracer.LogEvent("InferenceEngine",
                $"Applied PositiveIntrospection for {agentId}: {fromFormula} ⊢ {derivedFormula}");
        }
    }

    // Rule 5: Negative Introspection (axiom 5) — ¬K_a(φ) ⊢ K_a(¬K_a(φ))
    private void ApplyNegativeIntrospection(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var agentPropIds = p.GetFacts(EpistemicLayer.SystemKnowledge)
            .Select(f => f.Proposition.Id)
            .ToHashSet();

        var allKnownIds = state.Participants.Values
            .SelectMany(ps => ps.GetFacts(EpistemicLayer.SystemKnowledge))
            .Where(f => !IsMetaFact(f))
            .Select(f => f.Proposition.Id)
            .Distinct();

        foreach (var propId in allKnownIds)
        {
            if (agentPropIds.Contains(propId)) continue;

            var metaId = $"neg_introspect_{agentId}_{propId}";
            if (p.GetFacts(EpistemicLayer.SystemKnowledge).Any(f => f.Proposition.Id == metaId)) continue;

            var metaProp = new Proposition(metaId, $"agent {agentId} does not know: {propId}");
            var metaFact = new Fact(metaProp, FactSource.Inferred, DateTime.UtcNow,
                ConfidenceLevel.Certain, FactStatus.Knowledge, [], propId);
            derived.Add(metaFact);

            var fromFormula    = $"¬K_{agentId}({propId})";
            var derivedFormula = $"K_{agentId}(¬K_{agentId}({propId}))";
            rules.Add(new AppliedRule("NegativeIntrospection", fromFormula, derivedFormula, agentId));
            tracer.LogEvent("InferenceEngine",
                $"Applied NegativeIntrospection for {agentId}: {fromFormula} ⊢ {derivedFormula}");
        }
    }

    // Rule 6: Knowledge Sharing — K_a(φ) ∧ announced to G ⊢ K_a(K_b(φ)) for b ∈ G
    private void ApplyKnowledgeSharingInGroup(EpistemicState state,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var participants = state.Participants.Keys.ToList();

        foreach (var sourceAgent in participants)
        {
            var sourceFacts = state.GetParticipant(sourceAgent)
                .GetFacts(EpistemicLayer.SystemKnowledge)
                .Where(f => f.ModalDepth.Count > 0)
                .ToList();

            foreach (var fact in sourceFacts)
            {
                foreach (var targetAgent in fact.ModalDepth)
                {
                    if (targetAgent == sourceAgent) continue;
                    if (!state.HasParticipant(targetAgent)) continue;

                    var higherOrderId = $"knows_{sourceAgent}_{targetAgent}_{fact.Proposition.Id}";
                    var alreadyExists = state.GetParticipant(sourceAgent)
                        .GetFacts(EpistemicLayer.SystemBelievesUserKnows)
                        .Any(f => f.Proposition.Id == higherOrderId);
                    if (alreadyExists) continue;

                    var higherProp = new Proposition(higherOrderId,
                        $"{sourceAgent} knows that {targetAgent} knows: {fact.Proposition.Content}");
                    var higherFact = new Fact(higherProp, FactSource.Inferred, DateTime.UtcNow,
                        fact.Confidence, FactStatus.Knowledge, [sourceAgent, targetAgent],
                        fact.Proposition.Id);
                    derived.Add(higherFact);

                    var fromFormula    = $"K_{sourceAgent}({fact.Proposition.Id}) ∧ announced to {targetAgent}";
                    var derivedFormula = $"K_{sourceAgent}(K_{targetAgent}({fact.Proposition.Id}))";
                    rules.Add(new AppliedRule("KnowledgeSharing", fromFormula, derivedFormula, sourceAgent));
                    tracer.LogEvent("InferenceEngine",
                        $"Applied KnowledgeSharing for {sourceAgent}: {fromFormula} ⊢ {derivedFormula}");
                }
            }
        }
    }

    // Rule 7: Common Knowledge Induction — ∀a∈G: K_a(φ) ∧ ∀a∈G: K_a(∀b∈G: K_b(φ)) ⊢ C_G(φ)
    private void ApplyCommonKnowledgeInduction(EpistemicState state,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var group = state.Participants.Keys.ToList();
        if (group.Count < 2) return;

        var sharedPropIds = group
            .Select(a => state.GetParticipant(a)
                .GetFacts(EpistemicLayer.SystemKnowledge)
                .Select(f => f.Proposition.Id)
                .ToHashSet())
            .Aggregate((acc, next) => { acc.IntersectWith(next); return acc; });

        foreach (var propId in sharedPropIds)
        {
            var allHaveHigherOrder = group.All(a =>
                state.GetParticipant(a)
                    .GetFacts(EpistemicLayer.SystemBelievesUserKnows)
                    .Any(f => f.Proposition.Id == propId || f.InferredFromId == propId));
            if (!allHaveHigherOrder) continue;

            var alreadyCommon = group.All(a =>
                state.GetParticipant(a)
                    .GetFacts(EpistemicLayer.ConfirmedCommon)
                    .Any(f => f.Proposition.Id == propId));
            if (alreadyCommon) continue;

            var sourceFact = state.GetParticipant(group[0])
                .GetFacts(EpistemicLayer.SystemKnowledge)
                .First(f => f.Proposition.Id == propId);

            var minConfidence = group
                .Select(a => state.GetParticipant(a)
                    .GetFacts(EpistemicLayer.SystemKnowledge)
                    .First(f => f.Proposition.Id == propId).Confidence)
                .Min();

            var commonFact = sourceFact with
            {
                Timestamp = DateTime.UtcNow,
                Source = FactSource.Inferred,
                Confidence = minConfidence,
                InferredFromId = propId
            };
            derived.Add(commonFact);

            var groupStr       = string.Join(",", group);
            var fromFormula    = $"∀a∈{{{groupStr}}}: K_a({propId}) ∧ ∀a∈{{{groupStr}}}: K_a(∀b: K_b({propId}))";
            var derivedFormula = $"C_{{{groupStr}}}({propId})";
            rules.Add(new AppliedRule("CommonKnowledgeInduction", fromFormula, derivedFormula, group[0]));
            tracer.LogEvent("InferenceEngine",
                $"Applied CommonKnowledgeInduction: {fromFormula} ⊢ {derivedFormula}");
        }
    }

    // Existential Generalization — K_a(P(c)) ⊢ K_a(∃x. P(x))
    private void ApplyExistentialGeneralization(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var predicateFacts = p.GetFacts(EpistemicLayer.SystemKnowledge)
            .Where(f => f.StructuredPredicate is not null && !f.IsNegated && !IsMetaFact(f))
            .ToList();

        var existingIds = p.GetFacts(EpistemicLayer.SystemKnowledge)
            .Select(f => f.Proposition.Id)
            .ToHashSet();

        foreach (var fact in predicateFacts)
        {
            var pred = fact.StructuredPredicate!;
            for (var i = 0; i < pred.Arguments.Count; i++)
            {
                // Existential over argument position i, fixing the preceding args as context key
                var existsId = $"exists_{pred.Name}_{i}_{string.Join("_", pred.Arguments.Take(i))}";
                if (existingIds.Contains(existsId)) continue;

                var varName = $"?{pred.Name.ToLowerInvariant()[0]}";
                var argList = pred.Arguments.Select((a, j) => j == i ? varName : a);
                var existsContent = $"∃x. {pred.Name}({string.Join(", ", argList)})";

                var existsProp = new Proposition(existsId, existsContent);
                var existsFact = new Fact(existsProp, FactSource.Inferred, DateTime.UtcNow,
                    fact.Confidence, FactStatus.Knowledge, [], fact.Proposition.Id);
                derived.Add(existsFact);
                existingIds.Add(existsId);

                var fromFormula    = $"K_{agentId}({pred})";
                var derivedFormula = $"K_{agentId}({existsContent})";
                rules.Add(new AppliedRule("ExistentialGeneralization", fromFormula, derivedFormula, agentId));
                tracer.LogEvent("InferenceEngine",
                    $"Applied ExistentialGeneralization for {agentId}: {fromFormula} ⊢ {derivedFormula}");
            }
        }
    }

    // Universal Instantiation — K_a(∀x. P(x) → Q(x)) ∧ K_a(P(c)) ⊢ K_a(Q(c))
    private void ApplyUniversalInstantiation(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var facts = p.GetFacts(EpistemicLayer.SystemKnowledge).ToList();

        var universalRules = facts.Where(f => f.Proposition.Content.StartsWith('∀')).ToList();

        foreach (var rule in universalRules)
        {
            var content = rule.Proposition.Content;
            var dotIdx = content.IndexOf('.');
            if (dotIdx < 0) continue;

            var body = content[(dotIdx + 1)..].Trim();
            if (!body.Contains(" → ")) continue;

            var parts = body.Split(" → ", 2);
            if (parts.Length != 2) continue;

            var antPattern = parts[0].Trim();
            var consPattern = parts[1].Trim();
            var antName = ExtractPredicateName(antPattern);
            var consName = ExtractPredicateName(consPattern);
            if (antName is null || consName is null) continue;

            foreach (var fact in facts)
            {
                if (fact.StructuredPredicate is null) continue;
                if (fact.StructuredPredicate.Name != antName) continue;

                var instId = $"ui_{consName}_{string.Join("_", fact.StructuredPredicate.Arguments)}";
                if (facts.Any(f => f.Proposition.Id == instId)) continue;

                var instContent = $"{consName}({string.Join(", ", fact.StructuredPredicate.Arguments)})";
                var instPred    = new Predicate(consName, fact.StructuredPredicate.Arguments.ToList());
                var instProp    = new Proposition(instId, instContent);
                var minConf     = (ConfidenceLevel)Math.Min((int)rule.Confidence, (int)fact.Confidence);
                var instFact    = new Fact(instProp, FactSource.Inferred, DateTime.UtcNow,
                    minConf, FactStatus.Knowledge, [], rule.Proposition.Id, instPred);
                derived.Add(instFact);

                var fromFormula    = $"K_{agentId}({content}) ∧ K_{agentId}({fact.StructuredPredicate})";
                var derivedFormula = $"K_{agentId}({instContent})";
                rules.Add(new AppliedRule("UniversalInstantiation", fromFormula, derivedFormula, agentId));
                tracer.LogEvent("InferenceEngine",
                    $"Applied UniversalInstantiation for {agentId}: {fromFormula} ⊢ {derivedFormula}");
            }
        }
    }

    // Conditional Belief Trigger: B_a^ψ(φ) ∧ K_a(ψ) ⊢ B_a(φ)
    private void ApplyConditionalBeliefTrigger(EpistemicState state, ParticipantId agentId,
        List<Fact> derived, List<AppliedRule> rules)
    {
        var p = state.GetParticipant(agentId);
        var conditionalBeliefs = p.GetFacts(EpistemicLayer.ConditionalBelief).ToList();
        var knownIds = p.GetFacts(EpistemicLayer.SystemKnowledge)
            .Select(f => f.Proposition.Id)
            .ToHashSet();
        var alreadyBeliefIds = p.GetFacts(EpistemicLayer.SystemBelief)
            .Select(f => f.Proposition.Id)
            .ToHashSet();

        foreach (var cb in conditionalBeliefs)
        {
            if (cb.ConditionPropositionId is null) continue;
            if (!knownIds.Contains(cb.ConditionPropositionId)) continue;

            var triggeredId = $"cb_triggered_{cb.Proposition.Id}";
            if (alreadyBeliefIds.Contains(triggeredId)) continue;

            var triggeredProp = new Proposition(triggeredId, cb.Proposition.Content);
            var triggeredFact = new Fact(triggeredProp, FactSource.Inferred, DateTime.UtcNow,
                cb.Confidence, FactStatus.Belief, [], cb.Proposition.Id,
                cb.StructuredPredicate, cb.IsNegated);
            derived.Add(triggeredFact);

            var fromFormula    = $"B_{agentId}^({cb.ConditionPropositionId})({cb.Proposition.Id}) ∧ K_{agentId}({cb.ConditionPropositionId})";
            var derivedFormula = $"B_{agentId}({cb.Proposition.Id})";
            rules.Add(new AppliedRule("ConditionalBeliefTrigger", fromFormula, derivedFormula, agentId));
            tracer.LogEvent("InferenceEngine",
                $"Applied ConditionalBeliefTrigger for {agentId}: {fromFormula} ⊢ {derivedFormula}");
        }
    }

    private static string? ExtractPredicateName(string pattern)
    {
        var idx = pattern.IndexOf('(');
        return idx > 0 ? pattern[..idx].Trim() : null;
    }

    private static bool DirectlyContradicts(Fact a, Fact b)
    {
        if (a.StructuredPredicate is null || b.StructuredPredicate is null) return false;
        return a.StructuredPredicate.Name == b.StructuredPredicate.Name &&
               a.StructuredPredicate.Arguments.SequenceEqual(
                   b.StructuredPredicate.Arguments, StringComparer.OrdinalIgnoreCase) &&
               a.IsNegated != b.IsNegated;
    }

    private static bool IsMetaFact(Fact fact) =>
        fact.Proposition.Id.StartsWith("neg_introspect_", StringComparison.OrdinalIgnoreCase) ||
        fact.Proposition.Id.StartsWith("knows_", StringComparison.OrdinalIgnoreCase) ||
        fact.Proposition.Id.StartsWith("mp_", StringComparison.OrdinalIgnoreCase);
}
