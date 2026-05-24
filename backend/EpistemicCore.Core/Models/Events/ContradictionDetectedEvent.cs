namespace EpistemicCore.Core.Models.Events;

public sealed record ContradictionDetectedEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    Fact ExistingFact,
    Fact IncomingFact
) : IEvent;
