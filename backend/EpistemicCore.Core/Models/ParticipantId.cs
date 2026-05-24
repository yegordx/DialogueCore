namespace EpistemicCore.Core.Models;

public sealed record ParticipantId(string Value)
{
    public override string ToString() => Value;
}
