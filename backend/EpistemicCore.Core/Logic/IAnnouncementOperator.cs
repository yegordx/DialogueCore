using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public interface IAnnouncementOperator
{
    // [φ!]ψ semantics: publicly announce φ, making it common knowledge among all participants
    AnnouncementResult PublicAnnounce(
        EpistemicState state,
        Fact phi,
        IReadOnlyList<ParticipantId> allParticipants);

    // [G!]φ semantics: announce φ only to group G — becomes C_G(φ) but outsiders stay unaware
    AnnouncementResult GroupAnnounce(
        EpistemicState state,
        Fact phi,
        IReadOnlyList<ParticipantId> group,
        IReadOnlyList<ParticipantId> allParticipants);
}

public sealed record AnnouncementResult(
    EpistemicState UpdatedState,
    string Operation,
    IReadOnlyList<ParticipantId> Audience,
    bool BecameCommonKnowledge,
    string Description);
