using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public interface IModelChecker
{
    bool Check(EpistemicState state, EpistemicFormula formula);
    ModelCheckResult CheckDetailed(EpistemicState state, EpistemicFormula formula);
}

public sealed record ModelCheckResult(
    bool Holds,
    string Reasoning,
    List<string> AppliedRules);
