using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace EpistemicCore.LLM;

public sealed class OpenAIClient(string apiKey, string model = "gpt-4o-mini")
{
    private static readonly HttpClient Http = new();

    private const string Endpoint = "https://api.openai.com/v1/chat/completions";

    public async Task<string> CompleteAsync(string systemPrompt, string userMessage)
    {
        var messages = new[]
        {
            new { role = "system", content = systemPrompt },
            new { role = "user",   content = userMessage  }
        };
        return await SendAsync(messages);
    }

    public async Task<string> ChatAsync(
        IReadOnlyList<(string Role, string Content)> messages,
        CancellationToken ct = default)
    {
        var payload = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray();
        return await SendAsync(payload, temperature: 0.7, ct);
    }

    private async Task<string> SendAsync(object messages, double temperature = 0.0, CancellationToken ct = default)
    {
        var request = new { model, messages, temperature, max_tokens = 1000 };
        var json = JsonSerializer.Serialize(request);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = content };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        var response = await Http.SendAsync(req, ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;
    }
}
