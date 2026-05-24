namespace EpistemicCore.Core.Logic;

public sealed record PredicateMetadata(
    string Name,
    int Arity,
    bool IsFunctional,
    IReadOnlyList<string> ArgumentTypes,
    string Description);
