namespace EpistemicCore.Core.Logic;

public sealed record Predicate(
    string Name,
    IReadOnlyList<string> Arguments)
{
    public override string ToString() =>
        $"{Name}({string.Join(", ", Arguments)})";

    public string Signature => $"{Name}/{Arguments.Count}";
}
