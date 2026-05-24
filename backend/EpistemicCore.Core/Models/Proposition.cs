namespace EpistemicCore.Core.Models;

public sealed record Proposition(string Id, string Content)
{
    public override string ToString() => Content;
}
