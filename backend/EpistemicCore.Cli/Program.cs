using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Pipeline;
using EpistemicCore.Core.Planning;
using EpistemicCore.Core.Storage;
using EpistemicCore.LLM;
using EpistemicCore.LLM.Agents;
using EpistemicCore.LLM.Tools;

var connectionString = Environment.GetEnvironmentVariable("POSTGRES_CONNECTION")
    ?? "Host=localhost;Port=5432;Database=epistemic_core;Username=epistemic;Password=epistemic_pass";

var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? throw new InvalidOperationException("OPENAI_API_KEY not set");
var tavilyKey = Environment.GetEnvironmentVariable("TAVILY_API_KEY"); // optional: web search

var sessionId = args.FirstOrDefault(a => !a.StartsWith("--")) ?? Guid.NewGuid().ToString()[..8];
var verbose = args.Contains("--verbose");

// Participants
var userId        = new ParticipantId("user");
var researcherId  = new ParticipantId("researcher");
var criticId      = new ParticipantId("critic");
var plannerId     = new ParticipantId("planner");
var communicatorId = new ParticipantId("communicator");

// Core infrastructure
var tracer           = new ExplainabilityTracer();
var openAiClient     = new OpenAIClient(apiKey);
var sessionStore     = new PostgresSessionStore(connectionString);
await sessionStore.EnsureSchemaAsync();
var predicateOntology = new PredicateOntology();

// Engine layer
var modelChecker       = new ModelChecker(tracer);
var inferenceEngine    = new InferenceEngine(modelChecker, tracer);
var reasoner           = new EpistemicReasoner(tracer, communicatorId);
var selectionFunction      = new ConfidenceBasedSelection(tracer);
var postulateVerifier      = new PostulateVerifier(predicateOntology, tracer);
var agmBeliefReviser       = new AgmBeliefReviser(postulateVerifier, modelChecker, predicateOntology, selectionFunction, tracer);
var announcementOperator   = new AnnouncementOperator(tracer);

// LLM bridge
var contradictionDetector = new FormalContradictionDetector(predicateOntology, tracer);

var eventParser          = new EventParser(openAiClient, tracer, predicateOntology);
var responseGenerator    = new ResponseGenerator(openAiClient, tracer);
var goalGenerator        = new GoalGenerator(openAiClient, tracer);
var intentDetector       = new LlmIntentDetector(openAiClient, tracer);
var explanationGenerator = new LlmExplanationGenerator(openAiClient, tracer);
var goalChecker          = new FormalGoalChecker(modelChecker, tracer);

// Tools
var toolRegistry = new ToolRegistry();
if (!string.IsNullOrWhiteSpace(tavilyKey))
    toolRegistry.Register(new WebSearchTool(tavilyKey));

// Planning & group epistemics
var lifecycleManager      = new GoalLifecycleManager(tracer);
var commonKnowledgeTracker = new CommonKnowledgeTracker(tracer);
var distributedAggregator = new LlmDistributedKnowledgeAggregator(openAiClient, tracer);

// Agents
var researcher  = new ResearcherAgent(researcherId,   tracer, toolRegistry, openAiClient);
var critic      = new CriticAgent(criticId,           tracer, contradictionDetector, openAiClient);
var planner     = new PlannerAgent(plannerId,         tracer, openAiClient);
var communicator = new CommunicatorAgent(communicatorId, tracer, responseGenerator, explanationGenerator);
var agents = new List<IAgent> { researcher, critic, planner, communicator };

// Unified pipeline
var pipeline = new UnifiedPipeline(
    agents, userId, reasoner, eventParser,
    intentDetector, lifecycleManager, goalGenerator,
    predicateOntology,
    commonKnowledgeTracker, distributedAggregator,
    inferenceEngine, goalChecker, tracer,
    agmBeliefReviser, announcementOperator);

// Load or create session
var state = await sessionStore.LoadStateAsync(sessionId) ?? new EpistemicState();
if (!state.HasParticipant(userId)) state.AddParticipant(userId);
foreach (var agent in agents)
    if (!state.HasParticipant(agent.Id)) state.AddParticipant(agent.Id);

Console.WriteLine($"Session: {sessionId} | Mode: Unified");
Console.WriteLine("Type \"exit\" to quit.");
Console.WriteLine("---");

while (true)
{
    Console.Write("[USER]: ");
    var input = Console.ReadLine();
    if (input is null || input.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase)) break;

    var result = await pipeline.ProcessTurnAsync(state, input);
    state = result.UpdatedState;
    await sessionStore.SaveStateAsync(sessionId, state);

    // Thinking block
    if (result.AgentResults.TryGetValue(communicatorId, out var comm) && comm.Explanation is not null)
    {
        Console.WriteLine($"[THINKING]: {comm.Explanation.ReasoningChain}");
        if (comm.Explanation.Gaps.Count > 0)
            Console.WriteLine($"  Gaps: {string.Join(", ", comm.Explanation.Gaps)}");
    }

    Console.WriteLine($"[SYSTEM]: {result.UserReply}");

    // Mode and active goals
    Console.WriteLine($"[MODE]: {result.Mode}");
    foreach (var group in result.GoalGroups.Where(g => !g.IsComplete))
    {
        var achieved = group.Goals.Count(g => g.IsAchieved);
        var goalList = string.Join(", ", group.Goals.Select(g =>
            $"{g.TargetProposition.Id}{(g.IsAchieved ? "✓" : "✗")}"));
        Console.WriteLine($"  {group.GroupId} ({achieved}/{group.Goals.Count}): {goalList}");
    }

    // Group epistemics summary
    Console.WriteLine($"[COMMON]: {result.CommonKnowledge.CurrentCommonKnowledge.Count} facts known to all agents");
    Console.WriteLine($"[INFERENCE]: {result.Inference.DerivedFacts.Count} facts derived via {result.Inference.AppliedRules.Count} rules");

    // Verbose trace
    if (verbose)
    {
        Console.WriteLine("[TRACE]:");
        foreach (var entry in result.Trace)
            Console.WriteLine($"  → {entry.Step}: {entry.Description}");
    }

    Console.WriteLine("---");
}
