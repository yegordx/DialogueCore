using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public interface IPostulateVerifier
{
    PostulateCheckResult VerifyExpansion(BeliefBase before, Fact phi, BeliefBase after);
    PostulateCheckResult VerifyContraction(BeliefBase before, string propositionId, BeliefBase after);
    PostulateCheckResult VerifyRevision(BeliefBase before, Fact phi, BeliefBase after);
    PostulateCheckResult VerifyIteratedRevision(
        BeliefBase original, Fact phi1, BeliefBase afterFirst, Fact phi2, BeliefBase afterSecond);
}

public sealed record PostulateCheckResult(
    bool AllSatisfied,
    Dictionary<string, bool> PostulateResults,
    List<string> Violations,
    string Operation);
