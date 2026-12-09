using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Pipeline;
using EpistemicCore.Core.Planning;
using EpistemicCore.LLM;
using EpistemicCore.LLM.Agents;
using EpistemicCore.LLM.Tools;

namespace EpistemicCore.Api.Services;

public interface IEpistemicComponents
{
    UnifiedPipeline BuildPipeline(
        string sessionId,
        ParticipantId userId,
        ParticipantId researcherId,
        ParticipantId criticId,
        ParticipantId plannerId,
        ParticipantId communicatorId);
}

public sealed class EpistemicComponents(string apiKey, string? tavilyKey = null) : IEpistemicComponents
{
    private readonly OpenAIClient _openAiClient = new(apiKey);

    public UnifiedPipeline BuildPipeline(
        string sessionId,
        ParticipantId userId,
        ParticipantId researcherId,
        ParticipantId criticId,
        ParticipantId plannerId,
        ParticipantId communicatorId)
    {
        var tracer            = new ExplainabilityTracer();
        var predicateOntology = new PredicateOntology();
        var modelChecker      = new ModelChecker(tracer);
        var inferenceEngine   = new InferenceEngine(modelChecker, tracer);
        var reasoner          = new EpistemicReasoner(tracer, communicatorId);
        var selectionFunction = new ConfidenceBasedSelection(tracer);
        var postulateVerifier = new PostulateVerifier(predicateOntology, tracer);
        var agmBeliefReviser  = new AgmBeliefReviser(postulateVerifier, modelChecker, predicateOntology, selectionFunction, tracer);
        var announcementOp    = new AnnouncementOperator(tracer);

        var eventParser       = new EventParser(_openAiClient, tracer, predicateOntology);
        var goalGenerator     = new GoalGenerator(_openAiClient, tracer);
        var intentDetector    = new LlmIntentDetector(_openAiClient, tracer);
        var explanationGen    = new LlmExplanationGenerator(_openAiClient, tracer);
        var responseGen       = new ResponseGenerator(_openAiClient, tracer);
        var goalChecker       = new FormalGoalChecker(modelChecker, tracer);
        var lifecycleManager  = new GoalLifecycleManager(tracer);
        var commonKnowledge   = new CommonKnowledgeTracker(tracer);
        var distributedAgg    = new LlmDistributedKnowledgeAggregator(_openAiClient, tracer);
        var contradictionDet  = new FormalContradictionDetector(predicateOntology, tracer);

        var toolRegistry = new ToolRegistry();
        if (!string.IsNullOrWhiteSpace(tavilyKey))
            toolRegistry.Register(new WebSearchTool(tavilyKey));
        var researcher   = new ResearcherAgent(researcherId,   tracer, toolRegistry, _openAiClient);
        var critic       = new CriticAgent(criticId,           tracer, contradictionDet, _openAiClient);
        var planner      = new PlannerAgent(plannerId,         tracer, _openAiClient);
        var communicator = new CommunicatorAgent(communicatorId, tracer, responseGen, explanationGen);
        var agents       = new List<IAgent> { researcher, critic, planner, communicator };

        return new UnifiedPipeline(
            agents, userId, reasoner, eventParser,
            intentDetector, lifecycleManager, goalGenerator,
            predicateOntology, commonKnowledge, distributedAgg,
            inferenceEngine, goalChecker, tracer,
            agmBeliefReviser, announcementOp);
    }
}
