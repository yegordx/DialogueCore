using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public interface IDialoguePlanner
{
    Task<DialoguePlan> DecideActionAsync(EpistemicState state, IReadOnlyList<DialogueGoal> goals);
    Task<bool> IsGoalAchievedAsync(EpistemicState state, DialogueGoal goal);
}
