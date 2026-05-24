namespace EpistemicCore.Core.Models.Events;

public sealed record ConditionalBeliefAssertedEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    Fact ConditionalFact,
    ParticipantId Target) : IEvent;
