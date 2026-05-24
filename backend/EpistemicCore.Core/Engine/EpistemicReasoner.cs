using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.Core.Engine;

public sealed class EpistemicReasoner(IExplainabilityTracer tracer, ParticipantId systemParticipantId) : IEpistemicReasoner
{
    private const int MaxModalDepth = 3;

    public EpistemicState ApplyEvent(EpistemicState state, IEvent @event)
    {
        switch (@event)
        {
            case PublicAnnouncementEvent e:
                ApplyPublicAnnouncement(state, e);
                break;
            case PrivateLearningEvent e:
                ApplyPrivateLearning(state, e);
                break;
            case UserConfirmationEvent e:
                ApplyUserConfirmation(state, e);
                break;
            case UncertaintyExpressionEvent e:
                ApplyUncertaintyExpression(state, e);
                break;
            case GroupAnnouncementEvent e:
                foreach (var p in e.Group)
                {
                    if (!state.HasParticipant(p)) state.AddParticipant(p);
                    state.GetParticipant(p).AddFact(EpistemicLayer.SystemKnowledge, e.Fact);
                    tracer.LogEvent("ApplyEvent",
                        $"GroupAnnouncement: added '{e.Fact.Proposition.Id}' to SystemKnowledge of '{p}' (group member)");
                }
                break;
            case ConditionalBeliefAssertedEvent e:
                if (state.HasParticipant(e.Target))
                {
                    state.GetParticipant(e.Target).AddFact(EpistemicLayer.ConditionalBelief, e.ConditionalFact);
                    tracer.LogEvent("ApplyEvent",
                        $"ConditionalBeliefAsserted: added '{e.ConditionalFact.Proposition.Id}' " +
                        $"(condition: {e.ConditionalFact.ConditionPropositionId}) to ConditionalBelief of '{e.Target}'");
                }
                break;
            case ContradictionDetectedEvent e:
                tracer.LogEvent("ApplyEvent", $"ContradictionDetected between '{e.ExistingFact.Proposition.Id}' and incoming — deferred to BeliefReviser", e);
                break;
            case ToolResultEvent:
                tracer.LogEvent("ApplyEvent", "ToolResultEvent received — not implemented, skipping");
                break;
            default:
                tracer.LogEvent("ApplyEvent", $"Unknown event type: {@event.GetType().Name} — skipping");
                break;
        }

        return state;
    }

    public bool Query(EpistemicState state, ParticipantId participant, Proposition prop, EpistemicLayer layer)
    {
        if (!state.HasParticipant(participant))
        {
            tracer.LogEvent("Query", $"Participant '{participant}' not found");
            return false;
        }

        var found = state.GetParticipant(participant)
            .GetFacts(layer)
            .Any(f => f.Proposition.Id == prop.Id);

        tracer.LogEvent("Query", $"Query '{prop.Id}' in {layer} for '{participant}': {found}");
        return found;
    }

    public bool QueryHigherOrder(EpistemicState state, IReadOnlyList<ParticipantId> modalChain, Proposition prop)
    {
        if (modalChain.Count == 0)
        {
            tracer.LogEvent("QueryHigherOrder", "Empty modal chain — returning false");
            return false;
        }

        if (modalChain.Count > MaxModalDepth)
        {
            tracer.LogEvent("QueryHigherOrder", $"Modal chain depth {modalChain.Count} exceeds max {MaxModalDepth} — returning false");
            return false;
        }

        // Base case: single agent — check SystemKnowledge
        if (modalChain.Count == 1)
            return Query(state, modalChain[0], prop, EpistemicLayer.SystemKnowledge);

        // K_a(K_b(...(φ))) — check that 'a' believes 'b' knows φ, i.e. φ is in SystemBelievesUserKnows for 'a'
        // then recursively verify the inner chain
        var observer = modalChain[0];
        var innerChain = modalChain.Skip(1).ToList();

        var outerHolds = Query(state, observer, prop, EpistemicLayer.SystemBelievesUserKnows);
        tracer.LogEvent("QueryHigherOrder",
            $"K_{observer}(chain[{innerChain.Count}]) for '{prop.Id}': outer={outerHolds}");

        if (!outerHolds)
            return false;

        return QueryHigherOrder(state, innerChain, prop);
    }

    private void ApplyPublicAnnouncement(EpistemicState state, PublicAnnouncementEvent e)
    {
        EnsureParticipant(state, systemParticipantId);

        state.GetParticipant(systemParticipantId).AddFact(EpistemicLayer.SystemKnowledge, e.Fact);
        tracer.LogEvent("ApplyEvent", $"PublicAnnouncement: added '{e.Fact.Proposition.Id}' to SystemKnowledge of '{systemParticipantId}'");

        foreach (var audience in e.Audience)
        {
            EnsureParticipant(state, audience);
            state.GetParticipant(audience).AddFact(EpistemicLayer.SystemBelievesUserKnows, e.Fact);
            tracer.LogEvent("ApplyEvent", $"PublicAnnouncement: added '{e.Fact.Proposition.Id}' to SystemBelievesUserKnows of '{audience}'");
        }
    }

    private void ApplyPrivateLearning(EpistemicState state, PrivateLearningEvent e)
    {
        EnsureParticipant(state, e.Recipient);

        state.GetParticipant(e.Recipient).AddFact(EpistemicLayer.SystemKnowledge, e.Fact);
        tracer.LogEvent("ApplyEvent", $"PrivateLearning: added '{e.Fact.Proposition.Id}' to SystemKnowledge of '{e.Recipient}'");
    }

    private void ApplyUserConfirmation(EpistemicState state, UserConfirmationEvent e)
    {
        EnsureParticipant(state, e.SourceParticipant);

        var participant = state.GetParticipant(e.SourceParticipant);
        var existing = participant
            .GetFacts(EpistemicLayer.SystemBelievesUserKnows)
            .FirstOrDefault(f => f.Proposition.Id == e.Proposition.Id);

        if (existing is null)
        {
            tracer.LogEvent("ApplyEvent", $"UserConfirmation: fact '{e.Proposition.Id}' not found in SystemBelievesUserKnows of '{e.SourceParticipant}' — skipping");
            return;
        }

        if (e.Confirmed)
        {
            participant.RemoveFact(EpistemicLayer.SystemBelievesUserKnows, existing);
            participant.AddFact(EpistemicLayer.ConfirmedCommon, existing);
            tracer.LogEvent("ApplyEvent", $"UserConfirmation: '{e.Proposition.Id}' confirmed — moved to ConfirmedCommon for '{e.SourceParticipant}'");
        }
        else
        {
            var downgraded = existing with { Confidence = Downgrade(existing.Confidence) };
            participant.RemoveFact(EpistemicLayer.SystemBelievesUserKnows, existing);
            participant.AddFact(EpistemicLayer.SystemBelievesUserKnows, downgraded);
            tracer.LogEvent("ApplyEvent", $"UserConfirmation: '{e.Proposition.Id}' denied — confidence downgraded {existing.Confidence} → {downgraded.Confidence}");
        }
    }

    private static ConfidenceLevel Downgrade(ConfidenceLevel level) => level switch
    {
        ConfidenceLevel.Certain  => ConfidenceLevel.Likely,
        ConfidenceLevel.Likely   => ConfidenceLevel.Unsure,
        ConfidenceLevel.Unsure   => ConfidenceLevel.Unlikely,
        ConfidenceLevel.Unlikely => ConfidenceLevel.Unlikely,
        _ => level
    };

    private void ApplyUncertaintyExpression(EpistemicState state, UncertaintyExpressionEvent e)
    {
        EnsureParticipant(state, e.SourceParticipant);
        var participant = state.GetParticipant(systemParticipantId);

        foreach (var layer in Enum.GetValues<EpistemicLayer>())
        {
            var existing = participant.GetFacts(layer)
                .FirstOrDefault(f => f.Proposition.Id == e.TargetProposition.Id);
            if (existing is null) continue;

            var downgraded = existing with { Confidence = e.NewConfidence };
            participant.RemoveFact(layer, existing);
            participant.AddFact(layer, downgraded);
            tracer.LogEvent("ApplyEvent",
                $"UncertaintyExpression: downgraded '{existing.Proposition.Id}' from {existing.Confidence} to {downgraded.Confidence}");
        }
    }

    private static void EnsureParticipant(EpistemicState state, ParticipantId id)
    {
        if (!state.HasParticipant(id))
            state.AddParticipant(id);
    }
}
