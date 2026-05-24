using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public interface IAgmOperator
{
    AgmResult Expand(BeliefBase k, Fact phi);
    AgmResult Contract(BeliefBase k, string propositionId);
    AgmResult Revise(BeliefBase k, Fact phi);
    AgmResult ReviseMultiple(BeliefBase k, IReadOnlyList<Fact> phis);
}

public sealed record AgmResult(
    BeliefBase Result,
    string Operation,
    string Description,
    List<Fact> AddedFacts,
    List<Fact> RemovedFacts);

public sealed record RevisionHistoryEntry(
    DateTime Timestamp,
    Fact RevisionInput,
    AgmResult Result);
