using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

// S5 semantics: reflexivity (T), transitivity (4), symmetry (5)
public sealed class ModelChecker(IExplainabilityTracer tracer) : IModelChecker
{
    public bool Check(EpistemicState state, EpistemicFormula formula)
        => CheckDetailed(state, formula).Holds;

    public ModelCheckResult CheckDetailed(EpistemicState state, EpistemicFormula formula)
    {
        var rules = new List<string>();
        var holds = Eval(state, formula, rules);
        var reasoning = rules.Count > 0
            ? string.Join(" → ", rules)
            : (holds ? "Trivially true" : "Trivially false");
        return new ModelCheckResult(holds, reasoning, rules);
    }

    private bool Eval(EpistemicState state, EpistemicFormula formula, List<string> rules)
    {
        switch (formula)
        {
            case Atom(var propId):
            {
                var holds = state.Participants.Values
                    .Any(p => p.GetFacts(EpistemicLayer.SystemKnowledge)
                        .Any(f => f.Proposition.Id == propId));
                var rule = $"Atom({propId})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case Not(var inner):
            {
                var innerHolds = Eval(state, inner, rules);
                var rule = $"Not({inner})={!innerHolds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return !innerHolds;
            }

            case And(var left, var right):
            {
                var l = Eval(state, left, rules);
                var r = Eval(state, right, rules);
                var rule = $"And={l && r}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return l && r;
            }

            case Or(var left, var right):
            {
                var l = Eval(state, left, rules);
                var r = Eval(state, right, rules);
                var rule = $"Or={l || r}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return l || r;
            }

            case Implies(var ant, var cons):
            {
                var a = Eval(state, ant, rules);
                var c = Eval(state, cons, rules);
                var holds = !a || c;
                var rule = $"Implies({ant}→{cons})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case Knows(var agent, var inner):
                return EvalKnows(state, agent, inner, rules);

            case Believes(var agent, var inner):
            {
                if (!state.HasParticipant(agent))
                {
                    rules.Add($"Believes_{agent}: no participant");
                    return false;
                }
                // Belief uses SystemBelief layer — less strict than knowledge
                var holds = inner is Atom(var pid) &&
                    state.GetParticipant(agent)
                        .GetFacts(EpistemicLayer.SystemBelief)
                        .Any(f => f.Proposition.Id == pid);
                var rule = $"Believes_{agent}({inner})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case EveryoneKnows(var group, var inner):
            {
                var holds = group.All(a => EvalKnows(state, a, inner, rules));
                var rule = $"E_{{{string.Join(",", group)}}}({inner})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case CommonKnowledge(var group, var inner):
            {
                // C_G(φ) holds if φ is in ConfirmedCommon for all group members
                if (inner is not Atom(var propId))
                {
                    rules.Add($"C_G: non-atomic inner formula not supported for ConfirmedCommon lookup");
                    return false;
                }
                var holds = group.All(a =>
                    state.HasParticipant(a) &&
                    state.GetParticipant(a)
                        .GetFacts(EpistemicLayer.ConfirmedCommon)
                        .Any(f => f.Proposition.Id == propId));
                var rule = $"C_{{{string.Join(",", group)}}}({inner})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case DistributedKnowledge(var group, var inner):
            {
                // D_G(φ) holds if the union of all group members' knowledge entails φ
                if (inner is not Atom(var propId))
                {
                    rules.Add($"D_G: non-atomic inner formula not supported for distributed lookup");
                    return false;
                }
                var holds = group
                    .Where(state.HasParticipant)
                    .SelectMany(a => state.GetParticipant(a).GetFacts(EpistemicLayer.SystemKnowledge))
                    .Any(f => f.Proposition.Id == propId);
                var rule = $"D_{{{string.Join(",", group)}}}({inner})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case ImplicitKnowledge(var group, var inner):
            {
                // I_G(φ): union of group's SystemKnowledge entails φ (weaker than D_G — any member suffices)
                if (inner is not Atom(var propId))
                {
                    rules.Add($"I_G: non-atomic inner not supported");
                    return false;
                }
                var holds = group
                    .Where(state.HasParticipant)
                    .SelectMany(a => state.GetParticipant(a).GetFacts(EpistemicLayer.SystemKnowledge))
                    .Any(f => f.Proposition.Id == propId);
                var rule = $"I_{{{string.Join(",", group)}}}({inner})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case ConditionalKnowledge(var agent, var condition, var knowledge):
            {
                if (!state.HasParticipant(agent))
                {
                    rules.Add($"K_{agent}(? | ?): no participant");
                    return false;
                }
                var condHolds = Eval(state, condition, rules);
                if (!condHolds)
                {
                    rules.Add($"K_{agent}({knowledge} | {condition}): condition false, vacuously true");
                    return true;
                }
                var knowsCond = Eval(state, new Knows(agent, knowledge), rules);
                var rule = $"K_{agent}({knowledge} | {condition})={knowsCond} [condition true]";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return knowsCond;
            }

            case ConditionalBelief(var agent, var condition, var belief):
            {
                if (!state.HasParticipant(agent))
                {
                    rules.Add($"B_{agent}^?: no participant");
                    return false;
                }

                // Direct lookup: both condition and belief are atomic
                if (belief is Atom(var beliefId) && condition is Atom(var conditionId))
                {
                    var found = state.GetParticipant(agent)
                        .GetFacts(EpistemicLayer.ConditionalBelief)
                        .Any(f => f.Proposition.Id == beliefId &&
                                  f.ConditionPropositionId == conditionId);
                    var rule = $"B_{agent}^({conditionId})({beliefId})={found}";
                    rules.Add(rule);
                    tracer.LogEvent("ModelChecker", rule);
                    return found;
                }

                // Fallback: if condition is false, vacuously true; otherwise evaluate belief
                var conditionHolds = Eval(state, condition, rules);
                if (!conditionHolds)
                {
                    rules.Add($"B_{agent}^(condition false): vacuously true");
                    return true;
                }
                return Eval(state, new Believes(agent, belief), rules);
            }

            case PredicateAtom(var pred):
            {
                var holds = state.Participants.Values
                    .Any(p => p.GetFacts(EpistemicLayer.SystemKnowledge)
                        .Any(f => f.StructuredPredicate is not null &&
                                  f.StructuredPredicate.Equals(pred) &&
                                  !f.IsNegated));
                var rule = $"PredicateAtom({pred})={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case Exists(var variable, var body):
            {
                var holds = EvaluateExistential(state, variable, body, rules);
                var rule = $"∃{variable}.{body}={holds}";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            case ForAll(var variable, var body):
            {
                // Collect all candidate values for the variable
                var candidates = CollectCandidateValues(state, variable);
                var holds = candidates.Count > 0 &&
                    candidates.All(val => Eval(state, Substitute(body, variable, val), rules));
                var rule = $"∀{variable}.{body}={holds} [{candidates.Count} candidates]";
                rules.Add(rule);
                tracer.LogEvent("ModelChecker", rule);
                return holds;
            }

            default:
                rules.Add($"Unknown formula type: {formula.GetType().Name}");
                return false;
        }
    }

    private bool EvaluateExistential(EpistemicState state, string variable, EpistemicFormula body, List<string> rules)
    {
        // Optimised path: Knows(agent, PredicateAtom(P)) with variable args — try unification against facts
        if (body is Knows(var agent, PredicateAtom(var pattern)) && state.HasParticipant(agent))
        {
            var agentFacts = state.GetParticipant(agent).GetFacts(EpistemicLayer.SystemKnowledge);
            foreach (var fact in agentFacts)
            {
                if (fact.StructuredPredicate is null || fact.IsNegated) continue;
                if (fact.StructuredPredicate.Name != pattern.Name) continue;
                if (fact.StructuredPredicate.Arguments.Count != pattern.Arguments.Count) continue;

                // Try to unify: match each argument — variable or literal
                var unified = true;
                for (var i = 0; i < pattern.Arguments.Count; i++)
                {
                    var patArg = pattern.Arguments[i];
                    var factArg = fact.StructuredPredicate.Arguments[i];
                    if (patArg.StartsWith('?')) continue;  // variable — matches anything
                    if (!patArg.Equals(factArg, StringComparison.OrdinalIgnoreCase))
                    {
                        unified = false;
                        break;
                    }
                }

                if (unified)
                {
                    rules.Add($"Unify ∃{variable}: {pattern} matched {fact.StructuredPredicate}");
                    return true;
                }
            }
            return false;
        }

        // General path: substitute and evaluate
        var candidates = CollectCandidateValues(state, variable);
        return candidates.Any(val => Eval(state, Substitute(body, variable, val), rules));
    }

    // Collect all argument values from structured predicates as candidate bindings for a variable
    private static List<string> CollectCandidateValues(EpistemicState state, string variable)
    {
        return state.Participants.Values
            .SelectMany(p => p.GetFacts(EpistemicLayer.SystemKnowledge))
            .Where(f => f.StructuredPredicate is not null)
            .SelectMany(f => f.StructuredPredicate!.Arguments)
            .Distinct()
            .ToList();
    }

    // Substitute all occurrences of ?variable with a concrete value in the formula
    private static EpistemicFormula Substitute(EpistemicFormula formula, string variable, string value) =>
        formula switch
        {
            Atom a => a,
            PredicateAtom(var pred) => new PredicateAtom(
                new Predicate(pred.Name,
                    pred.Arguments.Select(a => a == $"?{variable}" ? value : a).ToList())),
            Not(var f) => new Not(Substitute(f, variable, value)),
            And(var l, var r) => new And(Substitute(l, variable, value), Substitute(r, variable, value)),
            Or(var l, var r) => new Or(Substitute(l, variable, value), Substitute(r, variable, value)),
            Implies(var a, var c) => new Implies(Substitute(a, variable, value), Substitute(c, variable, value)),
            Knows(var ag, var f) => new Knows(ag, Substitute(f, variable, value)),
            Believes(var ag, var f) => new Believes(ag, Substitute(f, variable, value)),
            Exists(var v, var b) => v == variable ? formula : new Exists(v, Substitute(b, variable, value)),
            ForAll(var v, var b) => v == variable ? formula : new ForAll(v, Substitute(b, variable, value)),
            ImplicitKnowledge(var g, var f) => new ImplicitKnowledge(g, Substitute(f, variable, value)),
            ConditionalKnowledge(var ag, var cond, var know) => new ConditionalKnowledge(
                ag, Substitute(cond, variable, value), Substitute(know, variable, value)),
            ConditionalBelief(var ag, var cond, var bel) => new ConditionalBelief(
                ag, Substitute(cond, variable, value), Substitute(bel, variable, value)),
            _ => formula
        };

    private bool EvalKnows(EpistemicState state, ParticipantId agent, EpistemicFormula inner, List<string> rules)
    {
        if (!state.HasParticipant(agent))
        {
            rules.Add($"K_{agent}: no participant");
            return false;
        }

        var p = state.GetParticipant(agent);

        if (inner is Atom(var propId))
        {
            var holds = p.GetFacts(EpistemicLayer.SystemKnowledge)
                .Any(f => f.Proposition.Id == propId);
            var rule = $"K_{agent}({propId})={holds}";
            rules.Add(rule);
            tracer.LogEvent("ModelChecker", rule);
            return holds;
        }

        if (inner is Knows(var otherAgent, var innerFormula) && innerFormula is Atom(var innerPropId))
        {
            // K_a(K_b(φ)): agent a believes that agent b knows φ — check SystemBelievesUserKnows
            var holds = p.GetFacts(EpistemicLayer.SystemBelievesUserKnows)
                .Any(f => f.Proposition.Id == innerPropId);
            var rule = $"K_{agent}(K_{otherAgent}({innerPropId}))={holds} [higher-order]";
            rules.Add(rule);
            tracer.LogEvent("ModelChecker", rule);
            return holds;
        }

        // Fallback: recursively verify inner formula is true in the global state
        // (S5 reflexivity: if φ is true, agent knows it given perfect introspection)
        var fallbackHolds = Eval(state, inner, rules);
        var fallbackRule = $"K_{agent}({inner})={fallbackHolds} [S5-reflexivity-fallback]";
        rules.Add(fallbackRule);
        tracer.LogEvent("ModelChecker", fallbackRule);
        return fallbackHolds;
    }
}
