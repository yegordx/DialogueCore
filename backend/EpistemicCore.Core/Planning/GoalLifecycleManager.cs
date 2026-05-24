using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public sealed class GoalLifecycleManager(IExplainabilityTracer tracer) : IGoalLifecycleManager
{
    private readonly List<GoalGroup> _groups = [];
    private bool _justCompleted;

    public IReadOnlyList<GoalGroup> Groups => _groups;

    public IReadOnlyList<DialogueGoal> ActiveGoals =>
        _groups
            .Where(g => !g.IsComplete && !g.IsPaused)
            .SelectMany(g => g.Goals)
            .ToList();

    public DialogueMode CurrentMode
    {
        get
        {
            if (_justCompleted)
                return DialogueMode.GoalCompleted;

            var activeGroups = _groups.Count(g => !g.IsComplete && !g.IsPaused);
            return activeGroups switch
            {
                0 => DialogueMode.FreeFlow,
                1 => DialogueMode.GoalPursuit,
                _ => DialogueMode.MultiGoalParallel
            };
        }
    }

    public void AddGroup(GoalGroup group)
    {
        _groups.Add(group);
        tracer.LogEvent("GoalLifecycle", $"Added group '{group.GroupId}': {group.IntentDescription} ({group.Goals.Count} goals)");
    }

    public async Task UpdateProgressAsync(EpistemicState state, IDialoguePlanner planner)
    {
        _justCompleted = false;

        foreach (var group in _groups.Where(g => !g.IsComplete && !g.IsPaused))
        {
            var allAchieved = true;
            foreach (var goal in group.Goals)
            {
                var achieved = await planner.IsGoalAchievedAsync(state, goal);
                if (achieved != goal.IsAchieved)
                {
                    goal.IsAchieved = achieved;
                    if (achieved)
                        tracer.LogEvent("GoalLifecycle",
                            $"Goal '{goal.TargetProposition.Id}' in group '{group.GroupId}' achieved");
                }
                if (!achieved) allAchieved = false;
            }

            if (allAchieved && group.Goals.Count > 0 && !group.IsComplete)
            {
                group.IsComplete = true;
                _justCompleted = true;
                tracer.LogEvent("GoalLifecycle", $"Group '{group.GroupId}' completed: {group.IntentDescription}");
            }
        }
    }

    public void PauseGroup(string groupId)
    {
        var group = _groups.FirstOrDefault(g => g.GroupId == groupId);
        if (group is null) return;
        group.IsPaused = true;
        tracer.LogEvent("GoalLifecycle", $"Group '{groupId}' paused");
    }

    public void ResumeGroup(string groupId)
    {
        var group = _groups.FirstOrDefault(g => g.GroupId == groupId);
        if (group is null) return;
        group.IsPaused = false;
        tracer.LogEvent("GoalLifecycle", $"Group '{groupId}' resumed");
    }

    public void AbandonGroup(string groupId)
    {
        var group = _groups.FirstOrDefault(g => g.GroupId == groupId);
        if (group is null) return;
        group.IsComplete = true;
        tracer.LogEvent("GoalLifecycle", $"Group '{groupId}' abandoned");
    }
}
