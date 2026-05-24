namespace EpistemicCore.Core.Models;

public sealed class EpistemicState
{
    private readonly Dictionary<ParticipantId, ParticipantState> _participants = new();

    public IReadOnlyDictionary<ParticipantId, ParticipantState> Participants => _participants;

    public int TotalRevisionCount { get; set; }

    public void AddParticipant(ParticipantId id) =>
        _participants.TryAdd(id, new ParticipantState(id));

    public ParticipantState GetParticipant(ParticipantId id) => _participants[id];

    public bool HasParticipant(ParticipantId id) => _participants.ContainsKey(id);
}
