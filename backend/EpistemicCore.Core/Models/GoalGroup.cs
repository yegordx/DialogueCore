using EpistemicCore.Core.Planning;

namespace EpistemicCore.Core.Models;

public sealed class GoalGroup
{
    public required string GroupId { get; init; }
    public required string IntentDescription { get; init; }
    public List<DialogueGoal> Goals { get; init; } = [];
    public DateTime StartedAt { get; init; }
    public bool IsComplete { get; set; }
    public bool IsPaused { get; set; }
}
