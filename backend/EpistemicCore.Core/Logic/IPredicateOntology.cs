namespace EpistemicCore.Core.Logic;

public interface IPredicateOntology
{
    void Register(PredicateMetadata metadata);
    PredicateMetadata? GetMetadata(string predicateName);
    bool IsFunctional(string predicateName);
    IReadOnlyList<PredicateMetadata> All { get; }
}
