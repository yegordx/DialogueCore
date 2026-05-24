using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public sealed class DialoguePlanner(
    IEpistemicReasoner reasoner,
    IExplainabilityTracer tracer,
    FormalGoalChecker goalChecker) : IDialoguePlanner
{
    public Task<DialoguePlan> DecideActionAsync(EpistemicState state, IReadOnlyList<DialogueGoal> goals)
    {
        // Priority 1: contradiction
        var contradiction = FindContradiction(state);
        if (contradiction is not null)
        {
            tracer.LogEvent("Planner", $"Contradiction detected on '{contradiction.Id}' — selecting Clarify");
            return Task.FromResult(new DialoguePlan(DialogueAction.Clarify, contradiction, "Contradiction detected between known facts"));
        }

        // Priority 2: unmet goals
        foreach (var goal in goals)
        {
            if (goalChecker.IsAchieved(state, goal))
                continue;

            // Fact known to system but not in required layer — assert it
            var knownGoal = goal with { RequiredLayer = EpistemicLayer.SystemKnowledge, FormalCondition = null };
            if (goalChecker.IsAchieved(state, knownGoal))
            {
                tracer.LogEvent("Planner",
                    $"Goal '{goal.TargetProposition.Id}' not in {goal.RequiredLayer} but known — selecting Assert");
                return Task.FromResult(new DialoguePlan(DialogueAction.Assert, goal.TargetProposition,
                    "Goal not yet achieved — asserting fact"));
            }

            tracer.LogEvent("Planner", $"Goal '{goal.TargetProposition.Id}' unknown — selecting Ask");
            return Task.FromResult(new DialoguePlan(DialogueAction.Ask, goal.TargetProposition,
                "Goal not yet achieved — fact unknown, asking user"));
        }

        // Priority 3: low-confidence facts
        var uncertainFact = FindUncertainFact(state);
        if (uncertainFact is not null)
        {
            tracer.LogEvent("Planner",
                $"Low-confidence fact '{uncertainFact.Proposition.Id}' ({uncertainFact.Confidence}) — selecting Ask");
            return Task.FromResult(new DialoguePlan(DialogueAction.Ask, uncertainFact.Proposition,
                "Low confidence fact — seeking clarification"));
        }

        tracer.LogEvent("Planner", "No specific action required — selecting RespondNormally");
        return Task.FromResult(new DialoguePlan(DialogueAction.RespondNormally, null, "No specific action required"));
    }

    public Task<bool> IsGoalAchievedAsync(EpistemicState state, DialogueGoal goal)
        => Task.FromResult(goalChecker.IsAchieved(state, goal));

    private static Proposition? FindContradiction(EpistemicState state)
    {
        foreach (var participantState in state.Participants.Values)
        {
            var conflict = participantState.GetAllFacts()
                .GroupBy(f => f.Proposition.Id)
                .FirstOrDefault(g => g.Select(f => f.Proposition.Content).Distinct().Count() > 1);

            if (conflict is not null)
                return conflict.First().Proposition;
        }
        return null;
    }

    private static Fact? FindUncertainFact(EpistemicState state)
    {
        foreach (var participantState in state.Participants.Values)
        {
            var uncertain = participantState
                .GetFacts(EpistemicLayer.SystemKnowledge)
                .FirstOrDefault(f => f.Confidence is ConfidenceLevel.Unsure or ConfidenceLevel.Unlikely);

            if (uncertain is not null)
                return uncertain;
        }
        return null;
    }
}
