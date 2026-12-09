using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public sealed record ToolResult(bool Success, string Content, string Source, ConfidenceLevel Confidence);

public interface IToolRegistry
{
    bool HasTool(string toolName);
    Task<ToolResult?> ExecuteAsync(string toolName, string query);
}
