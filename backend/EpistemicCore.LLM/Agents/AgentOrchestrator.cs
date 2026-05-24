using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;
using EpistemicCore.Core.Pipeline;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.LLM.Agents;

public sealed class AgentOrchestrator(
    List<IAgent> agents,
    ParticipantId userId,
    IEpistemicReasoner reasoner,
    IEventParser eventParser,
    IExplainabilityTracer tracer,
    ICommonKnowledgeTracker commonKnowledgeTracker,
    IDistributedKnowledgeAggregator distributedAggregator,
    IInferenceEngine inferenceEngine)
{
    public async Task<MultiAgentTurnResult> RunTurnAsync(
        EpistemicState sharedState,
        string userMessage,
        IReadOnlyList<DialogueGoal> goals)
    {
        tracer.Clear();
        tracer.LogEvent("Orchestrator", $"Starting multi-agent turn for: '{userMessage}'");

        var systemId = agents.FirstOrDefault(a => a.Role == AgentRole.Communicator)?.Id
            ?? new ParticipantId("system");

        // Step 1: Parse user message into events
        var goalIds = goals.Select(g => g.TargetProposition.Id).ToList();
        var events = await eventParser.ParseAsync(userMessage, sharedState, userId, systemId, goalIds);
        tracer.LogEvent("Orchestrator", $"Parsed {events.Count} events from user message");

        // Step 2: Apply parsed events to shared state
        foreach (var @event in events)
            sharedState = reasoner.ApplyEvent(sharedState, @event);

        // Step 3: Run each agent in order: Researcher → Critic → Planner → Communicator
        var agentResults = new Dictionary<ParticipantId, AgentTurnResult>();
        var allProducedEvents = new List<IEvent>(events);

        var orderedAgents = agents.OrderBy(a => a.Role switch
        {
            AgentRole.Researcher   => 0,
            AgentRole.Critic       => 1,
            AgentRole.Planner      => 2,
            AgentRole.Communicator => 3,
            _                      => 4
        }).ToList();

        string? userReply = null;

        foreach (var agent in orderedAgents)
        {
            tracer.LogEvent("Orchestrator", $"Running agent '{agent.Id}' ({agent.Role})");

            if (!sharedState.HasParticipant(agent.Id))
                sharedState.AddParticipant(agent.Id);

            var agentResult = await agent.ProcessTurnAsync(sharedState, allProducedEvents, userMessage);
            agentResults[agent.Id] = agentResult;

            foreach (var @event in agentResult.ProducedEvents)
            {
                sharedState = reasoner.ApplyEvent(sharedState, @event);
                allProducedEvents.Add(@event);
            }

            if (agentResult.MessageToGroup is not null)
                tracer.LogEvent($"Agent:{agent.Id}", $"→ {agentResult.MessageToGroup[..Math.Min(120, agentResult.MessageToGroup.Length)]}");

            if (agent.Role == AgentRole.Communicator)
                userReply = agentResult.MessageToGroup;
        }

        // Step 3.5: Run formal inference engine
        tracer.LogEvent("Orchestrator", "Running formal inference engine");
        var inferenceResult = await inferenceEngine.InferAsync(sharedState);

        tracer.LogEvent("Orchestrator",
            $"Inference: derived {inferenceResult.DerivedFacts.Count} new facts via {inferenceResult.AppliedRules.Count} rule applications");

        foreach (var fact in inferenceResult.DerivedFacts)
        {
            var rule = inferenceResult.AppliedRules
                .FirstOrDefault(r => r.DerivedFormula.Contains(fact.Proposition.Id));

            var layer = rule?.RuleName switch
            {
                "PositiveIntrospection"      => EpistemicLayer.SystemBelievesUserKnows,
                "NegativeIntrospection"      => EpistemicLayer.SystemKnowledge,
                "KnowledgeSharing"           => EpistemicLayer.SystemBelievesUserKnows,
                "CommonKnowledgeInduction"   => EpistemicLayer.ConfirmedCommon,
                _                            => EpistemicLayer.SystemKnowledge
            };

            var targetAgent = rule?.Agent ?? orderedAgents[0].Id;
            if (sharedState.HasParticipant(targetAgent))
                sharedState.GetParticipant(targetAgent).AddFact(layer, fact);
        }

        // Step 4: Common knowledge update
        var groupIds = orderedAgents.Select(a => a.Id).ToList();
        var commonKnowledge = await commonKnowledgeTracker.UpdateAsync(sharedState, groupIds);
        tracer.LogEvent("Orchestrator",
            $"Common knowledge: {commonKnowledge.CurrentCommonKnowledge.Count} total, {commonKnowledge.NewlyCommonKnowledge.Count} new");

        // Step 5: Distributed knowledge synthesis
        var distributedKnowledge = await distributedAggregator.AggregateAsync(sharedState, groupIds, userMessage);
        tracer.LogEvent("Orchestrator", $"Distributed knowledge synthesis: {distributedKnowledge.Synthesis}");

        var trace = tracer.GetTrace().ToList();

        return new MultiAgentTurnResult(
            sharedState,
            userReply ?? "(no reply generated)",
            agentResults,
            commonKnowledge,
            distributedKnowledge,
            inferenceResult,
            trace);
    }
}
