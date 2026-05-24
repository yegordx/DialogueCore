using EpistemicCore.Core.Models;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.Core.Engine;

public interface IToolDecider
{
    Task<ToolDecision> DecideAsync(EpistemicState state, DialoguePlan plan, string userMessage);
}

public sealed record ToolDecision(bool ShouldUseTool, string? ToolName, string? Query, string? Reasoning);
