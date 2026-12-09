using EpistemicCore.Api.Mappers;
using EpistemicCore.Api.Models;
using EpistemicCore.Api.Services;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Pipeline;
using EpistemicCore.Core.Storage;
using EpistemicCore.LLM;
using Microsoft.AspNetCore.Mvc;

namespace EpistemicCore.Api.Controllers;

[ApiController]
[Route("api/dialogue")]
public sealed class DialogueController(
    SessionManager sessions,
    PostgresSessionStore sessionStore,
    IEpistemicComponents components,
    OpenAIClient openAiClient) : ControllerBase
{
    private static readonly List<ParticipantId> AgentIds =
    [
        new("user"), new("researcher"), new("critic"), new("planner"), new("communicator")
    ];

    private const int MaxBaselineHistory = 40;

    // POST /api/dialogue/session
    [HttpPost("session")]
    public async Task<ActionResult<StartSessionResponse>> StartSession()
    {
        var sessionId = Guid.NewGuid().ToString("N");
        var state     = CreateFreshState(AgentIds);

        sessions.CreateSession(sessionId, state, BuildPipeline(sessionId));
        await sessionStore.SaveStateAsync(sessionId, state);
        return Ok(new StartSessionResponse(sessionId));
    }

    // POST /api/dialogue/session/{sessionId}/message
    [HttpPost("session/{sessionId}/message")]
    public async Task<ActionResult<MessageResponse>> SendMessage(
        string sessionId, [FromBody] SendMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest("Text is required");

        var ctx = await GetOrRestoreAsync(sessionId);
        if (ctx is null) return NotFound($"Session '{sessionId}' not found");

        await ctx.Gate.WaitAsync();
        try
        {
            var result = await ctx.Pipeline.ProcessTurnAsync(ctx.State, request.Text);
            ctx.State = result.UpdatedState;
            await sessionStore.SaveStateAsync(sessionId, ctx.State);
            return Ok(ResponseMapper.Map(result, AgentIds));
        }
        finally
        {
            ctx.Gate.Release();
        }
    }

    // GET /api/dialogue/session/{sessionId}/state
    [HttpGet("session/{sessionId}/state")]
    public async Task<ActionResult<EpistemicStateSnapshotDto>> GetState(string sessionId)
    {
        var ctx = await GetOrRestoreAsync(sessionId);
        if (ctx is null) return NotFound($"Session '{sessionId}' not found");

        var snapshot = ResponseMapper.BuildStateOnly(ctx.State, AgentIds);
        return Ok(snapshot);
    }

    // POST /api/dialogue/baseline/message
    [HttpPost("baseline/message")]
    public async Task<ActionResult<BaselineMessageResponse>> Baseline(
        [FromBody] BaselineMessageRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest("Text is required");

        var messages = new List<(string Role, string Content)>
        {
            ("system", "You are a helpful conversational assistant. Respond naturally and concisely.")
        };

        // The client may send only the visible chat: user and assistant turns, no system prompts.
        foreach (var h in (request.History ?? []).TakeLast(MaxBaselineHistory))
        {
            if (string.IsNullOrWhiteSpace(h.Content)) continue;
            var role = h.Role == "assistant" ? "assistant" : "user";
            messages.Add((role, h.Content));
        }

        messages.Add(("user", request.Text));

        var reply = await openAiClient.ChatAsync(messages, ct);
        return Ok(new BaselineMessageResponse(reply));
    }

    // DELETE /api/dialogue/session/{sessionId}
    [HttpDelete("session/{sessionId}")]
    public async Task<IActionResult> DeleteSession(string sessionId)
    {
        sessions.DeleteSession(sessionId);
        await sessionStore.DeleteSessionAsync(sessionId);
        return NoContent();
    }

    /// <summary>Finds the session in memory or, after an API restart, loads it from PostgreSQL.</summary>
    private async Task<SessionContext?> GetOrRestoreAsync(string sessionId)
    {
        var ctx = sessions.GetSession(sessionId);
        if (ctx is not null) return ctx;

        var state = await sessionStore.LoadStateAsync(sessionId);
        if (state is null) return null;

        foreach (var p in AgentIds)
            if (!state.HasParticipant(p)) state.AddParticipant(p);

        return sessions.GetOrAdd(sessionId, state, BuildPipeline(sessionId));
    }

    private UnifiedPipeline BuildPipeline(string sessionId) =>
        components.BuildPipeline(
            sessionId,
            new ParticipantId("user"), new ParticipantId("researcher"), new ParticipantId("critic"),
            new ParticipantId("planner"), new ParticipantId("communicator"));

    private static EpistemicState CreateFreshState(IEnumerable<ParticipantId> participants)
    {
        var state = new EpistemicState();
        foreach (var p in participants)
            state.AddParticipant(p);
        return state;
    }
}
