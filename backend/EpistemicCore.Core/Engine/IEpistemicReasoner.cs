using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.Core.Engine;

public interface IEpistemicReasoner
{
    EpistemicState ApplyEvent(EpistemicState state, IEvent @event);

    bool Query(EpistemicState state, ParticipantId participant, Proposition prop, EpistemicLayer layer);

    bool QueryHigherOrder(EpistemicState state, IReadOnlyList<ParticipantId> modalChain, Proposition prop);
}
