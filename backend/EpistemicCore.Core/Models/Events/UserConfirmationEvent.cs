namespace EpistemicCore.Core.Models.Events;

public sealed record UserConfirmationEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    Proposition Proposition,
    bool Confirmed
) : IEvent;
