using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public sealed record RevisionResult(bool WasRevised, Fact? RemovedFact, string Reason);

public interface IBeliefReviser
{
    (EpistemicState NewState, RevisionResult Result) Revise(
        EpistemicState state,
        ParticipantId participant,
        Fact incomingFact);
}
