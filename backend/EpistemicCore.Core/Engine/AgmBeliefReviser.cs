using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.Core.Engine;

public sealed class AgmBeliefReviser(
    IPostulateVerifier postulateVerifier,
    IModelChecker modelChecker,
    IPredicateOntology predicateOntology,
    ISelectionFunction selectionFunction,
    IExplainabilityTracer tracer) : IBeliefReviser
{
    // Per-participant revision history for DP iterated postulate checking
    private readonly Dictionary<ParticipantId, List<(Fact Phi, BeliefBase Before, BeliefBase After)>>
        _revisionHistory = new();

    // Called by UnifiedPipeline after reasoner.ApplyEvent has already added the fact.
    // Resolves conflicts that may have been introduced into SystemKnowledge.
    public EpistemicState ReviseForEvent(EpistemicState state, PublicAnnouncementEvent ann)
    {
        var incomingFact = ann.Fact;

        // Target: participants that accumulate SystemKnowledge (not the broadcast audience)
        var targets = state.Participants.Keys
            .Where(p => state.GetParticipant(p).GetFacts(EpistemicLayer.SystemKnowledge).Any())
            .ToList();

        var anyRevised = false;
        foreach (var target in targets)
            state = ReviseForParticipant(state, target, incomingFact, ref anyRevised);

        // One logical revision = one increment, regardless of how many participants it touches
        if (anyRevised)
            state.TotalRevisionCount++;

        return state;
    }

    // IBeliefReviser entry point — used by DialoguePipeline (participant-based, pre-add).
    // Fact is NOT yet in state here; we handle full expand/contract ourselves.
    public (EpistemicState NewState, RevisionResult Result) Revise(
        EpistemicState state,
        ParticipantId participant,
        Fact incomingFact)
    {
        if (!state.HasParticipant(participant))
            return (state, new RevisionResult(false, null, "Participant not found"));

        var beforeFacts = state.GetParticipant(participant)
            .GetFacts(EpistemicLayer.SystemKnowledge).ToList();

        var revised = false;
        state = ReviseForParticipant(state, participant, incomingFact, ref revised);
        if (revised) state.TotalRevisionCount++;

        var afterFacts = state.GetParticipant(participant)
            .GetFacts(EpistemicLayer.SystemKnowledge).ToList();

        var removed = beforeFacts.Except(afterFacts).FirstOrDefault();
        var wasRevised = removed is not null;
        var reason = wasRevised
            ? $"Revised: removed '{removed!.Proposition.Id}' in favor of '{incomingFact.Proposition.Id}'"
            : "No conflict — no change";

        return (state, new RevisionResult(wasRevised, removed, reason));
    }

    // Core: fact is already in SystemKnowledge (added by reasoner). Find and resolve conflicts.
    private EpistemicState ReviseForParticipant(
        EpistemicState state, ParticipantId participant, Fact incomingFact, ref bool anyRevised)
    {
        if (!state.HasParticipant(participant)) return state;

        var participantState = state.GetParticipant(participant);
        var beliefs = participantState.GetFacts(EpistemicLayer.SystemKnowledge).ToList();
        var beforeBase = new BeliefBase(participant, beliefs, modelChecker);

        var conflicts = FindConflicts(beliefs, incomingFact);

        if (conflicts.Count == 0)
        {
            tracer.LogEvent("AgmBeliefReviser",
                $"No conflicts for '{incomingFact.Proposition.Id}' at '{participant}'");
            return state;
        }

        tracer.LogEvent("AgmBeliefReviser",
            $"AGM K * '{incomingFact.Proposition.Id}' for '{participant}': {conflicts.Count} conflict(s) found");

        foreach (var conflict in conflicts)
        {
            var winner = selectionFunction.Select(conflict, incomingFact);
            if (ReferenceEquals(winner, incomingFact))
            {
                participantState.RemoveFact(EpistemicLayer.SystemKnowledge, conflict);
                // Cascade: remove contracted fact from ConfirmedCommon across all participants
                foreach (var pid in state.Participants.Keys)
                    state.GetParticipant(pid).RemoveFactById(EpistemicLayer.ConfirmedCommon, conflict.Proposition.Id);
                tracer.LogEvent("AGM:Contract",
                    $"Removed '{conflict.Proposition.Id}' from K via Levi identity (incoming won); cascade removed from C_G");
                anyRevised = true;
            }
            else
            {
                participantState.RemoveFact(EpistemicLayer.SystemKnowledge, incomingFact);
                tracer.LogEvent("AGM:Reject",
                    $"Rejected incoming '{incomingFact.Proposition.Id}' ('{conflict.Proposition.Id}' won)");
                // Incoming discarded — no point checking remaining conflicts
                break;
            }
        }

        var afterBeliefs = participantState.GetFacts(EpistemicLayer.SystemKnowledge).ToList();
        var afterBase = new BeliefBase(participant, afterBeliefs, modelChecker);

        // AGM single-revision postulate check — PostulateVerifier logs via AGM:Postulates internally
        postulateVerifier.VerifyRevision(beforeBase, incomingFact, afterBase);

        // DP iterated revision check
        if (!_revisionHistory.TryGetValue(participant, out var history))
        {
            history = new List<(Fact, BeliefBase, BeliefBase)>();
            _revisionHistory[participant] = history;
        }

        if (history.Count > 0)
        {
            var (prevPhi, prevBefore, prevAfter) = history[^1];
            var dpCheck = postulateVerifier.VerifyIteratedRevision(
                prevBefore, prevPhi, prevAfter, incomingFact, afterBase);
            // Always log so mapper can extract dpSatisfied
            tracer.LogEvent("AGM:Postulates",
                $"IteratedRevision (DP): {dpCheck.PostulateResults.Count(r => r.Value)}/{dpCheck.PostulateResults.Count} postulates satisfied" +
                (dpCheck.AllSatisfied ? "" : $", violations: {string.Join("; ", dpCheck.Violations)}"));
        }

        history.Add((incomingFact, beforeBase, afterBase));

        return state;
    }

    private List<Fact> FindConflicts(IEnumerable<Fact> beliefs, Fact phi)
    {
        var conflicts = new List<Fact>();
        foreach (var existing in beliefs)
        {
            if (existing.Proposition.Id == phi.Proposition.Id) continue;
            if (HasConflict(existing, phi)) conflicts.Add(existing);
        }
        return conflicts;
    }

    private bool HasConflict(Fact a, Fact b)
    {
        if (a.StructuredPredicate is null || b.StructuredPredicate is null) return false;
        if (a.StructuredPredicate.Name != b.StructuredPredicate.Name) return false;

        // Direct negation: P(args) vs ¬P(args)
        if (a.StructuredPredicate.Arguments.SequenceEqual(
                b.StructuredPredicate.Arguments, StringComparer.OrdinalIgnoreCase) &&
            a.IsNegated != b.IsNegated)
            return true;

        // Functional conflict: P(x,y) vs P(x,z) where P is functional and y≠z
        if (!a.IsNegated && !b.IsNegated)
        {
            var meta = predicateOntology.GetMetadata(a.StructuredPredicate.Name);
            if (meta?.IsFunctional == true && a.StructuredPredicate.Arguments.Count > 1)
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
        }

        return false;
    }
}
