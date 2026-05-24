using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.Core.Pipeline;

public sealed class UnifiedPipeline(
    List<IAgent> agents,
    ParticipantId userId,
    IEpistemicReasoner reasoner,
    IEventParser eventParser,
    IIntentDetector intentDetector,
    IGoalLifecycleManager lifecycleManager,
    IGoalGenerator goalGenerator,
    IPredicateOntology predicateOntology,
    ICommonKnowledgeTracker commonKnowledgeTracker,
    IDistributedKnowledgeAggregator distributedAggregator,
    IInferenceEngine inferenceEngine,
    FormalGoalChecker goalChecker,
    IExplainabilityTracer tracer,
    AgmBeliefReviser? beliefReviser = null,
    IAnnouncementOperator? announcementOperator = null)
{
    public async Task<UnifiedTurnResult> ProcessTurnAsync(
        EpistemicState sharedState,
        string userMessage)
    {
        tracer.Clear();
        tracer.LogEvent("Pipeline", $"Starting unified turn for: \"{userMessage}\"");

        var systemId = agents.First(a => a.Role == AgentRole.Communicator).Id;

        // Step 1: Parse user message
        var activeGoalIds = lifecycleManager.ActiveGoals.Select(g => g.TargetProposition.Id).ToList();
        var events = await eventParser.ParseAsync(userMessage, sharedState, userId, systemId, activeGoalIds);
        tracer.LogEvent("Pipeline", $"Parsed {events.Count} events");

        // Step 2: Apply events through standard reasoner
        foreach (var e in events)
            sharedState = reasoner.ApplyEvent(sharedState, e);

        // Step 2.5: AGM revision pass — resolve conflicts introduced by new facts
        if (beliefReviser is not null)
        {
            foreach (var e in events)
            {
                if (e is PublicAnnouncementEvent ann)
                    sharedState = beliefReviser.ReviseForEvent(sharedState, ann);
            }
        }

        // Step 2.6: DEL announcement operator — full higher-order + common knowledge propagation
        if (announcementOperator is not null)
        {
            var allParticipantIds = sharedState.Participants.Keys.ToList();
            foreach (var e in events)
            {
                if (e is PublicAnnouncementEvent ann)
                {
                    var result = announcementOperator.PublicAnnounce(sharedState, ann.Fact, allParticipantIds);
                    sharedState = result.UpdatedState;
                    tracer.LogEvent("Pipeline:DEL", $"[{ann.Fact.Proposition.Id}!] — {result.Description}");
                }
                else if (e is GroupAnnouncementEvent ga)
                {
                    var allIds = sharedState.Participants.Keys.ToList();
                    var result = announcementOperator.GroupAnnounce(sharedState, ga.Fact, ga.Group, allIds);
                    sharedState = result.UpdatedState;
                    tracer.LogEvent("Pipeline:DEL",
                        $"[G:{string.Join(",", ga.Group)}!]({ga.Fact.Proposition.Id}) — {result.Description}");
                }
            }
        }

        // Step 3: Intent detection → goal generation
        var intentResult = await intentDetector.DetectAsync(userMessage, sharedState, lifecycleManager.Groups);
        if (intentResult.NewIntentDetected && intentResult.IntentDescription is not null)
        {
            tracer.LogEvent("Pipeline", $"New intent: {intentResult.IntentDescription}");
            var newGoals = await goalGenerator.GenerateGoalsAsync(
                intentResult.IntentDescription, systemId, predicateOntology);
            var group = new GoalGroup
            {
                GroupId = Guid.NewGuid().ToString()[..8],
                IntentDescription = intentResult.IntentDescription,
                Goals = newGoals,
                StartedAt = DateTime.UtcNow
            };
            lifecycleManager.AddGroup(group);
            tracer.LogEvent("Pipeline", $"Activated group {group.GroupId} with {newGoals.Count} goals");
        }

        // Step 4: Run multi-agent system
        var orderedAgents = agents.OrderBy(a => a.Role switch
        {
            AgentRole.Researcher   => 0,
            AgentRole.Critic       => 1,
            AgentRole.Planner      => 2,
            AgentRole.Communicator => 3,
            _                      => 4
        }).ToList();

        var agentResults = new Dictionary<ParticipantId, AgentTurnResult>();
        var allEvents = new List<IEvent>(events);
        string? userReply = null;

        foreach (var agent in orderedAgents)
        {
            if (!sharedState.HasParticipant(agent.Id))
                sharedState.AddParticipant(agent.Id);

            tracer.LogEvent("Pipeline", $"Running agent '{agent.Id}' ({agent.Role})");
            var result = await agent.ProcessTurnAsync(sharedState, allEvents, userMessage);
            agentResults[agent.Id] = result;

            foreach (var e in result.ProducedEvents)
            {
                sharedState = reasoner.ApplyEvent(sharedState, e);
                if (beliefReviser is not null && e is PublicAnnouncementEvent ann)
                    sharedState = beliefReviser.ReviseForEvent(sharedState, ann);
                allEvents.Add(e);
            }

            if (result.MessageToGroup is not null)
                tracer.LogEvent($"Agent:{agent.Id}",
                    $"→ {result.MessageToGroup[..Math.Min(120, result.MessageToGroup.Length)]}");

            if (agent.Role == AgentRole.Communicator)
                userReply = result.MessageToGroup;
        }

        // Step 5: Formal inference
        tracer.LogEvent("Pipeline", "Running formal inference engine");
        var inferenceResult = await inferenceEngine.InferAsync(sharedState);
        tracer.LogEvent("Pipeline",
            $"Inference: derived {inferenceResult.DerivedFacts.Count} facts via {inferenceResult.AppliedRules.Count} rules");

        foreach (var fact in inferenceResult.DerivedFacts)
        {
            var rule = inferenceResult.AppliedRules
                .FirstOrDefault(r => r.DerivedFormula.Contains(fact.Proposition.Id));

            var layer = rule?.RuleName switch
            {
                "PositiveIntrospection"    => EpistemicLayer.SystemBelievesUserKnows,
                "KnowledgeSharing"         => EpistemicLayer.SystemBelievesUserKnows,
                "CommonKnowledgeInduction" => EpistemicLayer.ConfirmedCommon,
                _                          => EpistemicLayer.SystemKnowledge
            };

            var targetAgent = rule?.Agent ?? orderedAgents[0].Id;
            if (sharedState.HasParticipant(targetAgent))
                sharedState.GetParticipant(targetAgent).AddFact(layer, fact);
        }

        // Step 6: Update goal progress via FormalGoalChecker
        foreach (var group in lifecycleManager.Groups.Where(g => !g.IsComplete && !g.IsPaused))
        {
            foreach (var goal in group.Goals)
            {
                var achieved = goalChecker.IsAchieved(sharedState, goal);
                if (achieved && !goal.IsAchieved)
                {
                    goal.IsAchieved = true;
                    tracer.LogEvent("Pipeline", $"Goal achieved: {goal.TargetProposition.Id}");
                }
            }

            if (group.Goals.Count > 0 && group.Goals.All(g => g.IsAchieved) && !group.IsComplete)
            {
                group.IsComplete = true;
                tracer.LogEvent("Pipeline", $"Group completed: {group.IntentDescription}");
            }
        }

        // Step 7: Group epistemics
        var groupIds = orderedAgents.Select(a => a.Id).ToList();
        var commonKnowledge = await commonKnowledgeTracker.UpdateAsync(sharedState, groupIds);
        var distributedKnowledge = await distributedAggregator.AggregateAsync(sharedState, groupIds, userMessage);

        tracer.LogEvent("Pipeline",
            $"Common knowledge: {commonKnowledge.CurrentCommonKnowledge.Count} total, {commonKnowledge.NewlyCommonKnowledge.Count} new");
        tracer.LogEvent("Pipeline",
            $"Distributed knowledge: {distributedKnowledge.TotalUniqueFacts} unique facts, " +
            $"I_G={distributedKnowledge.ImplicitKnowledge.Count} implicit, " +
            $"{distributedKnowledge.AsymmetricKnowledge.Count} asymmetric");

        return new UnifiedTurnResult(
            sharedState,
            userReply ?? "(no reply)",
            agentResults,
            lifecycleManager.Groups.ToList(),
            lifecycleManager.CurrentMode,
            commonKnowledge,
            distributedKnowledge,
            inferenceResult,
            tracer.GetTrace().ToList());
    }

}

public sealed record UnifiedTurnResult(
    EpistemicState UpdatedState,
    string UserReply,
    Dictionary<ParticipantId, AgentTurnResult> AgentResults,
    List<GoalGroup> GoalGroups,
    DialogueMode Mode,
    CommonKnowledgeReport CommonKnowledge,
    DistributedKnowledgeReport DistributedKnowledge,
    InferenceResult Inference,
    List<TraceEntry> Trace);
