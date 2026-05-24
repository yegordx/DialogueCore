namespace EpistemicCore.Core.Models.Events;

public sealed record PrivateLearningEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    Fact Fact,
    ParticipantId Recipient
) : IEvent;
