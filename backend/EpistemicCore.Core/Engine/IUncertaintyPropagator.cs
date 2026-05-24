using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public interface IUncertaintyPropagator
{
    EpistemicState Propagate(EpistemicState state, ParticipantId participant, Fact updatedFact);
}
