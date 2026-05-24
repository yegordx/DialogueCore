using EpistemicCore.Core.Engine;

namespace EpistemicCore.LLM.Tools;

public interface IDialogueTool
{
    string Name { get; }
    string Description { get; }
    Task<ToolResult> ExecuteAsync(string query);
}
