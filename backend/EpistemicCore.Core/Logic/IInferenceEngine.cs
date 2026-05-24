using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public interface IInferenceEngine
{
    Task<InferenceResult> InferAsync(EpistemicState state, ParticipantId? agent = null);
}

public sealed record InferenceResult(
    List<Fact> DerivedFacts,
    List<AppliedRule> AppliedRules);

public sealed record AppliedRule(
    string RuleName,
    string FromFormula,
    string DerivedFormula,
    ParticipantId Agent);
