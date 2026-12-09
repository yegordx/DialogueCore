using EpistemicCore.Core.Engine;

namespace EpistemicCore.LLM.Tools;

public sealed class ToolRegistry : IToolRegistry
{
    private readonly Dictionary<string, IDialogueTool> _tools = new();

    public void Register(IDialogueTool tool) => _tools[tool.Name] = tool;

    public IReadOnlyList<IDialogueTool> AvailableTools => [.. _tools.Values];

    public bool HasTool(string toolName) => _tools.ContainsKey(toolName);

    public async Task<ToolResult?> ExecuteAsync(string toolName, string query)
    {
        if (!_tools.TryGetValue(toolName, out var tool))
            return null;

        return await tool.ExecuteAsync(query);
    }
}
