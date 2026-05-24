using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public interface IIntentDetector
{
    Task<IntentDetectionResult> DetectAsync(
        string userMessage,
        EpistemicState state,
        IReadOnlyList<GoalGroup> currentGroups);
}

public sealed record IntentDetectionResult(
    bool NewIntentDetected,
    string? IntentDescription,
    bool TopicShifted,
    string? ShiftedToGroupId);
