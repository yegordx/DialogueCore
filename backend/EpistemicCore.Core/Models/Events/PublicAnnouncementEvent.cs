namespace EpistemicCore.Core.Models.Events;

public sealed record PublicAnnouncementEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    Fact Fact,
    IReadOnlyList<ParticipantId> Audience
) : IEvent;
