using System.Net.Http.Json;
using System.Text.Json;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Models;

namespace EpistemicCore.LLM.Tools;

public sealed class WebSearchTool : IDialogueTool
{
    private static readonly HttpClient _http = new();
    private readonly string _apiKey;

    public string Name => "web_search";
    public string Description => "Search the web for factual information about a topic";

    public WebSearchTool(string apiKey) => _apiKey = apiKey;

    public async Task<ToolResult> ExecuteAsync(string query)
    {
        var payload = new
        {
            api_key = _apiKey,
            query,
            search_depth = "basic",
            max_results = 3
        };

        try
        {
            var response = await _http.PostAsJsonAsync("https://api.tavily.com/search", payload);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            var results = doc.RootElement.GetProperty("results");
            var snippets = new List<string>();

            foreach (var r in results.EnumerateArray())
            {
                if (r.TryGetProperty("content", out var content))
                    snippets.Add(content.GetString() ?? "");
            }

            var combined = string.Join(" ", snippets.Take(3));

            return new ToolResult(true, combined, $"web:{query}", ConfidenceLevel.Likely);
        }
        catch (Exception ex)
        {
            return new ToolResult(false, $"Search failed: {ex.Message}", "web", ConfidenceLevel.Unlikely);
        }
    }
}
