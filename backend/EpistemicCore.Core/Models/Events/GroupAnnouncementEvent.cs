namespace EpistemicCore.Core.Models.Events;

public sealed record GroupAnnouncementEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    Fact Fact,
    IReadOnlyList<ParticipantId> Group) : IEvent;
