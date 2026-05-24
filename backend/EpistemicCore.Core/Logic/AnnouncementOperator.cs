using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public sealed class AnnouncementOperator(IExplainabilityTracer tracer) : IAnnouncementOperator
{
    // [φ!] — DEL public announcement: φ becomes C_G among all participants
    public AnnouncementResult PublicAnnounce(
        EpistemicState state,
        Fact phi,
        IReadOnlyList<ParticipantId> allParticipants)
    {
        tracer.LogEvent("Announcement:Public",
            $"[{phi.Proposition.Id}!] — public announcement to {allParticipants.Count} participants");

        foreach (var p in allParticipants)
        {
            EnsureParticipant(state, p);
            var ps = state.GetParticipant(p);

            // 1. Add to SystemKnowledge
            if (!ps.GetFacts(EpistemicLayer.SystemKnowledge).Any(f => f.Proposition.Id == phi.Proposition.Id))
                ps.AddFact(EpistemicLayer.SystemKnowledge, phi);

            // 2. Higher-order: K_p(K_q(φ)) for every other participant q
            foreach (var other in allParticipants.Where(x => x != p))
            {
                var hoId = $"po_{p}_{other}_{phi.Proposition.Id}";
                if (ps.GetFacts(EpistemicLayer.SystemBelievesUserKnows).Any(f => f.Proposition.Id == hoId))
                    continue;
                var hoProp = new Proposition(hoId,
                    $"{p} knows that {other} knows: {phi.Proposition.Content}");
                var hoFact = phi with { Proposition = hoProp, InferredFromId = phi.Proposition.Id };
                ps.AddFact(EpistemicLayer.SystemBelievesUserKnows, hoFact);
            }

            // 3. Common knowledge
            if (!ps.GetFacts(EpistemicLayer.ConfirmedCommon).Any(f => f.Proposition.Id == phi.Proposition.Id))
                ps.AddFact(EpistemicLayer.ConfirmedCommon, phi);
        }

        tracer.LogEvent("Announcement:Public",
            $"[{phi.Proposition.Id}!] applied: C_{{{string.Join(",", allParticipants)}}}({phi.Proposition.Id})");

        return new AnnouncementResult(state, "PublicAnnounce", allParticipants, true,
            $"φ={phi.Proposition.Id} became C_G via public announcement");
    }

    // [G!]φ — group announcement: C_G(φ) holds within G, outsiders unaffected
    public AnnouncementResult GroupAnnounce(
        EpistemicState state,
        Fact phi,
        IReadOnlyList<ParticipantId> group,
        IReadOnlyList<ParticipantId> allParticipants)
    {
        tracer.LogEvent("Announcement:Group",
            $"[G:{string.Join(",", group)}!]({phi.Proposition.Id}) — group announcement");

        foreach (var p in group)
        {
            EnsureParticipant(state, p);
            var ps = state.GetParticipant(p);

            // 1. Add to SystemKnowledge
            if (!ps.GetFacts(EpistemicLayer.SystemKnowledge).Any(f => f.Proposition.Id == phi.Proposition.Id))
                ps.AddFact(EpistemicLayer.SystemKnowledge, phi);

            // 2. Higher-order within group only
            foreach (var other in group.Where(x => x != p))
            {
                var hoId = $"go_{p}_{other}_{phi.Proposition.Id}";
                if (ps.GetFacts(EpistemicLayer.SystemBelievesUserKnows).Any(f => f.Proposition.Id == hoId))
                    continue;
                var hoProp = new Proposition(hoId,
                    $"{p} knows that {other} knows: {phi.Proposition.Content}");
                var hoFact = phi with { Proposition = hoProp, InferredFromId = phi.Proposition.Id };
                ps.AddFact(EpistemicLayer.SystemBelievesUserKnows, hoFact);
            }

            // 3. Common knowledge within group
            if (!ps.GetFacts(EpistemicLayer.ConfirmedCommon).Any(f => f.Proposition.Id == phi.Proposition.Id))
                ps.AddFact(EpistemicLayer.ConfirmedCommon, phi);
        }

        var outsiders = allParticipants.Except(group).ToList();
        tracer.LogEvent("Announcement:Group",
            $"Outsiders ({string.Join(",", outsiders)}) remain unaware of {phi.Proposition.Id}");
        tracer.LogEvent("Announcement:Group",
            $"[G!]({phi.Proposition.Id}): C_{{{string.Join(",", group)}}}({phi.Proposition.Id}) holds");

        return new AnnouncementResult(state, "GroupAnnounce", group, true,
            $"φ={phi.Proposition.Id} became C_G within group, outsiders excluded");
    }

    private static void EnsureParticipant(EpistemicState state, ParticipantId id)
    {
        if (!state.HasParticipant(id)) state.AddParticipant(id);
    }
}
