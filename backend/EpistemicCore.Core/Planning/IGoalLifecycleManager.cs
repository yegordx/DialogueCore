using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public interface IGoalLifecycleManager
{
    IReadOnlyList<GoalGroup> Groups { get; }
    IReadOnlyList<DialogueGoal> ActiveGoals { get; }
    DialogueMode CurrentMode { get; }

    void AddGroup(GoalGroup group);
    Task UpdateProgressAsync(EpistemicState state, IDialoguePlanner planner);
    void PauseGroup(string groupId);
    void ResumeGroup(string groupId);
    void AbandonGroup(string groupId);
}
