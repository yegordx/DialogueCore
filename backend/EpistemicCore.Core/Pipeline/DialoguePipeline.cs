using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.Core.Pipeline;

public sealed class DialoguePipeline(
    IEpistemicReasoner reasoner,
    IBeliefReviser reviser,
    IDialoguePlanner planner,
    IExplainabilityTracer tracer,
    IEventParser eventParser,
    IResponseGenerator responseGenerator,
    IPredicateOntology predicateOntology,
    ParticipantId userParticipantId,
    ParticipantId systemParticipantId,
    IIntentDetector intentDetector,
    IGoalLifecycleManager lifecycleManager,
    IGoalGenerator goalGenerator,
    IContradictionDetector? contradictionDetector = null,
    IUncertaintyPropagator? uncertaintyPropagator = null,
    IToolDecider? toolDecider = null,
    IToolRegistry? toolRegistry = null)
{
    private readonly List<string> _recentMessages = new();

    public async Task<TurnResult> ProcessTurn(
        EpistemicState state,
        string userMessage,
        IReadOnlyList<DialogueGoal> goals)
    {
        tracer.Clear();

        var activeGoalIds = lifecycleManager.ActiveGoals.Select(g => g.TargetProposition.Id).ToList();

        // Step 1: ParseEvents
        tracer.LogEvent("ParseEvents", $"Parsing user message: '{userMessage}'");
        var events = await eventParser.ParseAsync(userMessage, state, userParticipantId, systemParticipantId, activeGoalIds);
        tracer.LogEvent("ParseEvents", $"Parsed {events.Count} events");

        // Step 2: Revise then ApplyEvents per fact
        tracer.LogEvent("ApplyEvents", $"Applying {events.Count} events to state");
        var contradictionFound = false;
        foreach (var @event in events)
        {
            var (participant, fact) = ExtractFact(@event);

            if (participant is not null && fact is not null)
            {
                // Semantic contradiction check
                if (contradictionDetector is not null)
                {
                    var contradiction = await contradictionDetector.DetectAsync(state, participant, fact);
                    if (contradiction is not null)
                    {
                        tracer.LogEvent("ContradictionDetector",
                            $"Semantic contradiction detected: '{contradiction.ExistingFact.Proposition.Content}' vs '{contradiction.IncomingFact.Proposition.Content}' (similarity={contradiction.SemanticSimilarity:F3})");
                        tracer.LogEvent("ContradictionDetector", $"Explanation: {contradiction.Explanation}");

                        var contradictionEvent = new ContradictionDetectedEvent(
                            Guid.NewGuid(), DateTime.UtcNow, participant,
                            contradiction.ExistingFact, contradiction.IncomingFact);
                        state = reasoner.ApplyEvent(state, contradictionEvent);
                        contradictionFound = true;
                    }
                }

                var (newState, revision) = reviser.Revise(state, participant, fact);
                state = newState;

                if (revision.WasRevised)
                {
                    tracer.LogEvent("Revise",
                        $"Revised '{fact.Proposition.Id}' for '{participant}': {revision.Reason}" +
                        (revision.RemovedFact is not null ? $" (removed: '{revision.RemovedFact.Proposition.Id}')" : ""));

                    if (uncertaintyPropagator is not null && revision.RemovedFact is not null
                        && fact.Confidence < revision.RemovedFact.Confidence)
                        state = uncertaintyPropagator.Propagate(state, participant, fact);
                }

                // Skip applying if incoming fact was discarded in favour of existing
                if (revision.WasRevised && revision.RemovedFact == fact)
                {
                    tracer.LogEvent("ApplyEvents", $"Skipped '{fact.Proposition.Id}' — incoming discarded by reviser");
                    continue;
                }
            }

            state = reasoner.ApplyEvent(state, @event);
        }
        tracer.LogEvent("ApplyEvents", "Events applied and revised");

        // Step 2.5: Intent Detection
        var intentResult = await intentDetector.DetectAsync(userMessage, state, lifecycleManager.Groups);
        if (intentResult.NewIntentDetected && intentResult.IntentDescription is not null)
        {
            tracer.LogEvent("IntentDetector", $"New intent detected: {intentResult.IntentDescription}");
            var newGoals = await goalGenerator.GenerateGoalsAsync(intentResult.IntentDescription, systemParticipantId, predicateOntology);
            var group = new GoalGroup
            {
                GroupId = Guid.NewGuid().ToString()[..8],
                IntentDescription = intentResult.IntentDescription,
                Goals = newGoals,
                StartedAt = DateTime.UtcNow
            };
            lifecycleManager.AddGroup(group);
            tracer.LogEvent("IntentDetector", $"Activated group {group.GroupId} with {newGoals.Count} goals");
        }

        if (intentResult.TopicShifted && intentResult.ShiftedToGroupId is not null)
            tracer.LogEvent("IntentDetector", $"Topic shifted to group {intentResult.ShiftedToGroupId}");

        // Step 2.6: Update goal progress
        await lifecycleManager.UpdateProgressAsync(state, planner);

        // Step 3: Plan
        var planGoals = lifecycleManager.ActiveGoals.Count > 0 ? lifecycleManager.ActiveGoals : goals;
        DialoguePlan plan;
        if (contradictionFound)
        {
            tracer.LogEvent("Plan", "Contradiction detected — overriding plan to Clarify");
            plan = new DialoguePlan(DialogueAction.Clarify, null, "Contradiction detected in epistemic state");
        }
        else
        {
            plan = await planner.DecideActionAsync(state, planGoals);
        }
        tracer.LogEvent("Plan", $"Selected action: {plan.Action}, Reasoning='{plan.Reasoning}'");

        // Step 4: Tool use (optional)
        if (toolDecider is not null && toolRegistry is not null)
        {
            var toolDecision = await toolDecider.DecideAsync(state, plan, userMessage);
            if (toolDecision.ShouldUseTool && toolDecision.ToolName is not null)
            {
                tracer.LogEvent("ToolUse", $"Executing tool '{toolDecision.ToolName}' with query: '{toolDecision.Query}'");
                var toolResult = await toolRegistry.ExecuteAsync(toolDecision.ToolName, toolDecision.Query ?? userMessage);

                if (toolResult is { Success: true })
                {
                    var toolProp = new Proposition($"tool_{toolDecision.ToolName}_{DateTime.UtcNow.Ticks}", toolResult.Content);
                    var toolFact = new Fact(toolProp, FactSource.Tool, DateTime.UtcNow, toolResult.Confidence, FactStatus.Knowledge, []);
                    var toolEvent = new PrivateLearningEvent(Guid.NewGuid(), DateTime.UtcNow, systemParticipantId, toolFact, systemParticipantId);
                    state = reasoner.ApplyEvent(state, toolEvent);
                    tracer.LogEvent("ToolUse", $"Tool result stored: '{toolResult.Source}'");
                }
                else
                {
                    tracer.LogEvent("ToolUse", $"Tool failed: '{toolResult?.Content}'");
                }
            }
        }

        // Step 5: Generate
        _recentMessages.Add($"User: {userMessage}");
        tracer.LogEvent("Generate", $"Generating reply for action: {plan.Action}");
        var activeGoals = lifecycleManager.ActiveGoals;
        var reply = await responseGenerator.GenerateAsync(plan, state, systemParticipantId, _recentMessages, userMessage, activeGoals);
        _recentMessages.Add($"System: {reply}");
        tracer.LogEvent("Generate", $"Reply: '{reply}'");

        return new TurnResult(state, reply, plan, tracer.GetTrace());
    }

    private (ParticipantId? participant, Fact? fact) ExtractFact(IEvent @event) => @event switch
    {
        PublicAnnouncementEvent e => (systemParticipantId, e.Fact),
        PrivateLearningEvent e    => (e.Recipient, e.Fact),
        _                         => (null, null)
    };
}
